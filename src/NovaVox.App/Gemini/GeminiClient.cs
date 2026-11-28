using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using NovaVox.Core.Config;
using NovaVox.Core.Gemini;
using NovaVox.Core.GameLog;
using NovaVox.Core.Localization;

namespace NovaVox.App.Gemini;

public sealed class GeminiReplyEventArgs : EventArgs
{
    public required string Reply { get; init; }
    public bool IsError { get; init; }
}

/// <summary>
/// Client Gemini (assistant IA embarqué) — port de Api._gemini_ask /
/// gemini_ask_text / _gemini_reply_thread (app.py), y compris la
/// recherche best-effort de contexte sur le wiki communautaire Star
/// Citizen (_gemini_wiki_reference_block/_wiki_extract_entity_en/
/// _wiki_search_page_title/_wiki_fetch_page_text) — voir
/// NovaVox.Core.Gemini.StarCitizenWiki pour la logique pure (JSON,
/// construction d'URL, HTML→texte) et BuildWikiReferenceBlockAsync
/// ci-dessous pour les appels réseau.
/// </summary>
public sealed class GeminiClient
{
    /// <summary>
    /// Connexion réseau robuste : IPv4 essayée en premier, 5 s maximum par
    /// adresse, puis les suivantes (IPv6). Sans ça, sur une connexion où
    /// l'IPv6 est cassée, .NET pouvait rester bloqué sur une adresse IPv6
    /// jusqu'au délai total (60 s) alors que le navigateur, lui, bascule
    /// tout de suite sur IPv4.
    /// </summary>
    private static readonly HttpClient Http = new(new SocketsHttpHandler
    {
        ConnectCallback = ConnectPreferIPv4Async,
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
    })
    { Timeout = TimeSpan.FromSeconds(65) };

    /// <summary>
    /// Langue utilisée pour traduire les messages de ConnectPreferIPv4Async
    /// (callback statique, partagé par tout le HttpClient statique, donc sans
    /// accès direct à Config.UiLanguage) — mise à jour juste avant chaque appel
    /// réseau par BuildReplyAsync/BuildWikiReferenceBlockAsync. Un seul assistant
    /// Gemini tournant à la fois dans l'appli, donc pas de conflit en pratique.
    /// </summary>
    private static volatile string _lastConnectLang = UiLocalization.DefaultLanguage;

    private static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> ConnectSentences = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.OrdinalIgnoreCase)
    {
        ["fr"] = new Dictionary<string, string>
        {
            ["noAttempt"] = "aucune tentative",
            ["dnsFailed"] = "résolution DNS de {0} impossible ({1})",
            ["connectOk"] = "{0} {1} OK en {2} ms",
            ["connectFailed"] = "{0} {1} échec ({2})",
            ["noResponseIn5s"] = "pas de réponse en 5 s",
            ["noAddressFor"] = "aucune adresse pour {0}",
            ["totalMsSuffix"] = " (total {0} ms)",
        },
        ["en"] = new Dictionary<string, string>
        {
            ["noAttempt"] = "no attempt",
            ["dnsFailed"] = "DNS resolution of {0} failed ({1})",
            ["connectOk"] = "{0} {1} OK in {2} ms",
            ["connectFailed"] = "{0} {1} failed ({2})",
            ["noResponseIn5s"] = "no response in 5 s",
            ["noAddressFor"] = "no address for {0}",
            ["totalMsSuffix"] = " (total {0} ms)",
        },
        ["nl"] = new Dictionary<string, string>
        {
            ["noAttempt"] = "geen poging",
            ["dnsFailed"] = "DNS-resolutie van {0} mislukt ({1})",
            ["connectOk"] = "{0} {1} OK in {2} ms",
            ["connectFailed"] = "{0} {1} mislukt ({2})",
            ["noResponseIn5s"] = "geen reactie binnen 5 s",
            ["noAddressFor"] = "geen adres voor {0}",
            ["totalMsSuffix"] = " (totaal {0} ms)",
        },
        ["es"] = new Dictionary<string, string>
        {
            ["noAttempt"] = "sin intento",
            ["dnsFailed"] = "resolución DNS de {0} fallida ({1})",
            ["connectOk"] = "{0} {1} OK en {2} ms",
            ["connectFailed"] = "{0} {1} fallo ({2})",
            ["noResponseIn5s"] = "sin respuesta en 5 s",
            ["noAddressFor"] = "sin dirección para {0}",
            ["totalMsSuffix"] = " (total {0} ms)",
        },
        ["it"] = new Dictionary<string, string>
        {
            ["noAttempt"] = "nessun tentativo",
            ["dnsFailed"] = "risoluzione DNS di {0} non riuscita ({1})",
            ["connectOk"] = "{0} {1} OK in {2} ms",
            ["connectFailed"] = "{0} {1} fallito ({2})",
            ["noResponseIn5s"] = "nessuna risposta in 5 s",
            ["noAddressFor"] = "nessun indirizzo per {0}",
            ["totalMsSuffix"] = " (totale {0} ms)",
        },
        ["de"] = new Dictionary<string, string>
        {
            ["noAttempt"] = "kein Versuch",
            ["dnsFailed"] = "DNS-Auflösung von {0} fehlgeschlagen ({1})",
            ["connectOk"] = "{0} {1} OK in {2} ms",
            ["connectFailed"] = "{0} {1} fehlgeschlagen ({2})",
            ["noResponseIn5s"] = "keine Antwort in 5 s",
            ["noAddressFor"] = "keine Adresse für {0}",
            ["totalMsSuffix"] = " (gesamt {0} ms)",
        },
    };

    private static string ConnectSentence(string key) =>
        (ConnectSentences.TryGetValue(_lastConnectLang, out var dict) ? dict : ConnectSentences["fr"]).GetValueOrDefault(key, key);

    /// <summary>Dernier résultat de connexion (adresses essayées, durée) — ajouté aux messages d'erreur pour le diagnostic.</summary>
    private static volatile string _lastConnectInfo = ConnectSentence("noAttempt");

    private static async ValueTask<Stream> ConnectPreferIPv4Async(SocketsHttpConnectionContext context, CancellationToken cancellationToken)
    {
        var host = context.DnsEndPoint.Host;
        var port = context.DnsEndPoint.Port;
        var clock = Stopwatch.StartNew();
        IPAddress[] addresses;
        try
        {
            addresses = await Dns.GetHostAddressesAsync(host, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            _lastConnectInfo = string.Format(ConnectSentence("dnsFailed"), host, e.Message);
            throw;
        }
        var attempts = new List<string>();
        Exception? lastError = null;
        foreach (var address in addresses.OrderBy(a => a.AddressFamily == AddressFamily.InterNetwork ? 0 : 1))
        {
            var family = address.AddressFamily == AddressFamily.InterNetwork ? "IPv4" : "IPv6";
            var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            var attemptClock = Stopwatch.StartNew();
            try
            {
                using var attempt = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                attempt.CancelAfter(TimeSpan.FromSeconds(5));
                await socket.ConnectAsync(new IPEndPoint(address, port), attempt.Token).ConfigureAwait(false);
                attempts.Add(string.Format(ConnectSentence("connectOk"), family, address, attemptClock.ElapsedMilliseconds));
                _lastConnectInfo = string.Join(" ; ", attempts);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch (Exception e) when ((e is SocketException || e is OperationCanceledException) && !cancellationToken.IsCancellationRequested)
            {
                socket.Dispose();
                lastError = e;
                attempts.Add(string.Format(ConnectSentence("connectFailed"), family, address, e is OperationCanceledException ? ConnectSentence("noResponseIn5s") : e.Message));
                _lastConnectInfo = string.Join(" ; ", attempts);
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        }
        _lastConnectInfo = attempts.Count == 0 ? string.Format(ConnectSentence("noAddressFor"), host) : string.Join(" ; ", attempts) + string.Format(ConnectSentence("totalMsSuffix"), clock.ElapsedMilliseconds);
        throw lastError ?? new SocketException((int)SocketError.HostNotFound);
    }

    private readonly List<GeminiMessage> _history = new();

    public AiConfig Config { get; }
    public AiConfigStore? Store { get; set; }
    public Func<GameLogState?>? GameLogStateProvider { get; set; }

    public event EventHandler<string>? UserMessageAdded;
    public event EventHandler<GeminiReplyEventArgs>? ReplyReceived;

    /// <summary>Traces "[Info] Wiki SC : ..." destinées au journal système de l'interface (voir _log côté Python).</summary>
    public event EventHandler<(string Message, string Kind)>? Log;

    public GeminiClient(AiConfig config, AiConfigStore? store = null)
    {
        Config = config;
        Store = store;
    }

    /// <summary>Question posée à voix haute (mot d'activation détecté par VoiceCommandDispatcher).</summary>
    public Task AskAsync(string question) => AskInternalAsync(question, forceVoiceOutput: null);

    /// <summary>Question TAPÉE dans un éventuel panneau de discussion — `speak` ne contrôle que cette réponse précise.</summary>
    public Task AskTextAsync(string question, bool speak = true) => AskInternalAsync(question, forceVoiceOutput: speak);

    private async Task AskInternalAsync(string question, bool? forceVoiceOutput)
    {
        question = question.Trim();
        if (question.Length == 0) return;

        _history.Add(new GeminiMessage("user", question));
        UserMessageAdded?.Invoke(this, question);

        // Bulle animée : état "Je réfléchis…" le temps de la requête.
        NovaVox.App.Speech.SpeechActivity.BeginThinking();
        (string Text, bool IsError) reply;
        try
        {
            reply = await BuildReplyAsync(question).ConfigureAwait(false);
        }
        finally
        {
            NovaVox.App.Speech.SpeechActivity.EndThinking();
        }

        _history.Add(new GeminiMessage("assistant", reply.Text));
        var trimmed = GeminiRequestBuilder.TrimHistory(_history);
        if (!ReferenceEquals(trimmed, _history))
        {
            _history.Clear();
            _history.AddRange(trimmed);
        }

        ReplyReceived?.Invoke(this, new GeminiReplyEventArgs { Reply = reply.Text, IsError = reply.IsError });
        // ReplyReceived : à l'appelant de décider de lire la réponse à voix
        // haute (should_speak = forceVoiceOutput ?? Config.GeminiVoiceOutput
        // côté Python — ce dernier réglage n'existe pas encore dans
        // AiConfig, voir TODO plus bas) sans jamais lire un message d'erreur.
    }

    private async Task<(string Text, bool IsError)> BuildReplyAsync(string question)
    {
        _lastConnectLang = Config.UiLanguage;
        var apiKey = Config.GeminiApiKey.Trim();
        if (apiKey.Length == 0)
        {
            return (UiLocalization.T(Config.UiLanguage, "gemini.error.noApiKey"), true);
        }

        var (used, limit) = GeminiQuota.SyncState(Config);
        Store?.Save(Config); // persiste une éventuelle remise à zéro quotidienne du compteur
        if (used >= limit)
        {
            var modelLabel = GeminiModels.AvailableModels.FirstOrDefault(m => m.Id == Config.GeminiModel)?.Label ?? Config.GeminiModel;
            var maxLimit = GeminiModels.AvailableModels.Max(m => GeminiModels.DailyLimitFor(m.Id));
            var switchHint = limit < maxLimit
                ? UiLocalization.T(Config.UiLanguage, "gemini.error.quotaSwitchHint")
                : "";
            return (string.Format(UiLocalization.T(Config.UiLanguage, "gemini.error.quotaReached"), limit, modelLabel, switchHint), true);
        }

        var gameStateBlock = GameLogStateProvider is not null ? GameStatePrompt.ToPromptBlock(GameLogStateProvider()) : "";
        var wikiBlock = Config.GeminiWikiEnabled && question.Length > 0
            ? await BuildWikiReferenceBlockAsync(question, apiKey, used, limit).ConfigureAwait(false)
            : "";

        var systemText = GeminiPrompt.BuildSystemPrompt(
            Config.GeminiName, Config.GeminiCustomContext, Config.UserName, Config.GeminiResponseLength, Config.UiLanguage)
            + gameStateBlock + wikiBlock;

        var requestBody = GeminiRequestBuilder.BuildRequestBody(_history, systemText, Config.GeminiResponseLength);
        var url = GeminiRequestBuilder.RequestUrl(Config.GeminiModel);

        GeminiQuota.RecordRequest(Config);
        Store?.Save(Config);

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new StringContent(requestBody.ToJsonString(), Encoding.UTF8, "application/json"),
            };
            request.Headers.Add("x-goog-api-key", apiKey);

            using var response = await Http.SendAsync(request).ConfigureAwait(false);
            var bodyText = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            var body = JsonNode.Parse(bodyText);

            if (!response.IsSuccessStatusCode)
            {
                var msg = GeminiRequestBuilder.ExtractErrorMessage(body);
                if (msg.Length == 0) msg = response.ReasonPhrase ?? response.StatusCode.ToString();
                return (string.Format(UiLocalization.T(Config.UiLanguage, "gemini.error.apiError"), (int)response.StatusCode, msg), true);
            }

            var text = GeminiRequestBuilder.ExtractReplyText(body);
            return (text.Length == 0 ? UiLocalization.T(Config.UiLanguage, "gemini.emptyReply") : text, false);
        }
        catch (TaskCanceledException)
        {
            return (string.Format(UiLocalization.T(Config.UiLanguage, "gemini.error.timeout"), _lastConnectInfo), true);
        }
        catch (HttpRequestException e)
        {
            return (string.Format(UiLocalization.T(Config.UiLanguage, "gemini.error.cannotContact"), e.Message, _lastConnectInfo), true);
        }
        catch (Exception e)
        {
            return (string.Format(UiLocalization.T(Config.UiLanguage, "gemini.error.generic"), e.Message), true);
        }
    }

    /// <summary>
    /// Best-effort : si la question semble viser une entité précise du jeu
    /// (vaisseau, objet, lieu...), cherche l'article correspondant sur le
    /// wiki communautaire Star Citizen et renvoie un bloc de contexte à
    /// ajouter au prompt système. Ne consomme le quota gratuit que s'il
    /// reste au moins 2 requêtes (1 pour cette recherche + 1 pour la
    /// vraie réponse) — et à la moindre erreur réseau/timeout, renvoie une
    /// chaîne vide sans jamais empêcher la réponse normale.
    /// </summary>
    private async Task<string> BuildWikiReferenceBlockAsync(string question, string apiKey, int quotaUsed, int quotaLimit)
    {
        if (quotaUsed + 2 > quotaLimit)
        {
            RaiseLog(UiLocalization.T(Config.UiLanguage, "gemini.wiki.skippedQuotaLow"), "info");
            return "";
        }

        // Nom de l'étape en cours, pour que le message d'erreur ci-dessous
        // précise LAQUELLE des 3 requêtes réseau a échoué plutôt qu'un
        // simple "ignorée (...)" sans indiquer où.
        var step = UiLocalization.T(Config.UiLanguage, "gemini.wiki.step.identifyingEntity");
        string term;
        string title;
        string extract;
        try
        {
            var recentHistory = _history.Skip(Math.Max(0, _history.Count - 6)).ToList();
            var prompt = StarCitizenWiki.BuildEntityExtractionPrompt(recentHistory, question);
            var entityRequestBody = StarCitizenWiki.BuildEntityExtractionRequestBody(prompt);
            var entityUrl = GeminiRequestBuilder.RequestUrl(Config.GeminiModel);

            using var entityCts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            using var entityRequest = new HttpRequestMessage(HttpMethod.Post, entityUrl)
            {
                Content = new StringContent(entityRequestBody.ToJsonString(), Encoding.UTF8, "application/json"),
            };
            entityRequest.Headers.Add("x-goog-api-key", apiKey);
            using var entityResponse = await Http.SendAsync(entityRequest, entityCts.Token).ConfigureAwait(false);
            entityResponse.EnsureSuccessStatusCode();
            var entityBodyText = await entityResponse.Content.ReadAsStringAsync().ConfigureAwait(false);
            GeminiQuota.RecordRequest(Config);
            Store?.Save(Config);

            var entityTerm = StarCitizenWiki.ExtractEntityTerm(JsonNode.Parse(entityBodyText));
            if (entityTerm is null)
            {
                RaiseLog(UiLocalization.T(Config.UiLanguage, "gemini.wiki.noEntityIdentified"), "info");
                return "";
            }
            term = entityTerm;

            step = UiLocalization.T(Config.UiLanguage, "gemini.wiki.step.searchingPage");
            using var searchCts = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            using var searchRequest = new HttpRequestMessage(HttpMethod.Get, StarCitizenWiki.SearchUrl(term));
            searchRequest.Headers.UserAgent.ParseAdd("Mozilla/5.0");
            using var searchResponse = await Http.SendAsync(searchRequest, searchCts.Token).ConfigureAwait(false);
            searchResponse.EnsureSuccessStatusCode();
            var searchBodyText = await searchResponse.Content.ReadAsStringAsync().ConfigureAwait(false);

            var foundTitle = StarCitizenWiki.ExtractSearchTitle(JsonNode.Parse(searchBodyText));
            if (foundTitle is null)
            {
                RaiseLog(string.Format(UiLocalization.T(Config.UiLanguage, "gemini.wiki.noPageFound"), term), "info");
                return "";
            }
            title = foundTitle;

            step = UiLocalization.T(Config.UiLanguage, "gemini.wiki.step.fetchingPageContent");
            using var pageCts = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            using var pageRequest = new HttpRequestMessage(HttpMethod.Get, StarCitizenWiki.PageUrl(title));
            pageRequest.Headers.UserAgent.ParseAdd("Mozilla/5.0");
            using var pageResponse = await Http.SendAsync(pageRequest, pageCts.Token).ConfigureAwait(false);
            pageResponse.EnsureSuccessStatusCode();
            var pageBodyText = await pageResponse.Content.ReadAsStringAsync().ConfigureAwait(false);

            var foundExtract = StarCitizenWiki.ExtractPageText(JsonNode.Parse(pageBodyText));
            if (foundExtract is null)
            {
                RaiseLog(string.Format(UiLocalization.T(Config.UiLanguage, "gemini.wiki.pageNoUsableContent"), title), "info");
                return "";
            }
            extract = foundExtract;
        }
        catch (Exception e)
        {
            RaiseLog(string.Format(UiLocalization.T(Config.UiLanguage, "gemini.wiki.searchSkippedDuring"), step, e.Message, _lastConnectInfo), "info");
            return "";
        }

        RaiseLog(string.Format(UiLocalization.T(Config.UiLanguage, "gemini.wiki.contextFound"), term, title, extract.Length), "info");
        return StarCitizenWiki.BuildReferenceBlock(title, extract);
    }

    private void RaiseLog(string message, string kind) => Log?.Invoke(this, (message, kind));
}
