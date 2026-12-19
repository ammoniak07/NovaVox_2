using Grpc.Core;
using Grpc.Net.Client;
using Sc.Game.Telemetry.V1;

namespace NovaVox.Core.Telemetry;

/// <summary>État de la connexion au service de télémétrie du jeu (voir GameTelemetryClient).</summary>
public enum TelemetryConnectionState
{
    /// <summary>Jamais démarré, ou arrêté explicitement (Stop/Dispose).</summary>
    Disconnected,
    /// <summary>Tentative de connexion ou de reconnexion en cours.</summary>
    Connecting,
    /// <summary>Flux de télémétrie ouvert, des frames arrivent.</summary>
    Connected,
    /// <summary>Phrase de passe absente ou incorrecte — voir Passphrase. Se reconnecte automatiquement si elle change.</summary>
    Unauthenticated,
    /// <summary>Service injoignable : jeu non lancé, pas encore en jeu, ou télémétrie désactivée dans les options. Cas normal et fréquent, pas une erreur à signaler bruyamment.</summary>
    Unavailable,
}

/// <summary>
/// Client du service de télémétrie en jeu de Star Citizen (gRPC local,
/// 127.0.0.1:2942 par défaut) — voir Telemetry/Proto/SOURCE.md pour la
/// provenance du schéma. Se connecte, maintient le flux TelemetryStream en
/// le reconnectant automatiquement après toute coupure (jeu fermé, relancé,
/// changement de phrase de passe...), et expose TriggerGameAction/
/// ListTriggerableActions à la demande.
///
/// Usage attendu : une seule instance pour toute l'application (comme
/// PiperTtsEngine), Host/Port/Passphrase réglables à tout moment (relus au
/// prochain essai de connexion, pas besoin de Stop/Start), Start() une
/// fois les réglages chargés, Dispose() à la fermeture de l'appli.
/// </summary>
public sealed class GameTelemetryClient : IDisposable
{
    /// <summary>Port par défaut du service (grpc.client.server.port côté jeu) — voir docs/telemetry-service.md du SDK.</summary>
    public const int DefaultPort = 2942;
    public const string DefaultHost = "127.0.0.1";

    /// <summary>Délai avant un nouvel essai après une coupure — volontairement pas trop court : le jeu met plusieurs secondes à (re)ouvrir le service à son propre démarrage.</summary>
    private static readonly TimeSpan ReconnectDelay = TimeSpan.FromSeconds(3);

    public string Host { get; set; } = DefaultHost;
    public int Port { get; set; } = DefaultPort;
    /// <summary>Phrase de passe envoyée à chaque appel ("authorization: Bearer <passphrase>") — voir Réglages > Télémétrie. Relue à chaque tentative de connexion : la changer ici suffit, pas besoin de redémarrer le client.</summary>
    public string Passphrase { get; set; } = "";

    private TelemetryConnectionState _state = TelemetryConnectionState.Disconnected;
    public TelemetryConnectionState State
    {
        get => _state;
        private set
        {
            if (_state == value) return;
            _state = value;
            StateChanged?.Invoke(this, value);
        }
    }

    /// <summary>Dernière frame reçue (toujours la plus récente : header.sequence croissant) — null tant qu'aucune n'est encore arrivée.</summary>
    public TelemetryStreamResponse? LatestFrame { get; private set; }

    public event EventHandler<TelemetryConnectionState>? StateChanged;
    public event EventHandler<TelemetryStreamResponse>? FrameReceived;

    private CancellationTokenSource? _cts;
    private Task? _loopTask;
    private GrpcChannel? _channel;

    static GameTelemetryClient()
    {
        // Le service du jeu n'est jamais chiffré (document officiel : "it doesn't
        // encrypt the connection") — sans ce commutateur, Grpc.Net.Client sur .NET
        // refuse tout canal http:// en HTTP/2 non chiffré.
        AppContext.SetSwitch("System.Net.Http.SocketsHttpHandler.Http2UnencryptedSupport", true);
    }

    /// <summary>Démarre (ou redémarre après un Stop) la boucle connexion+flux+reconnexion en arrière-plan. Sans effet si déjà démarrée.</summary>
    public void Start()
    {
        if (_loopTask is not null) return;
        _cts = new CancellationTokenSource();
        _loopTask = Task.Run(() => RunLoopAsync(_cts.Token));
    }

    /// <summary>Arrête la boucle et ferme la connexion ; Start() peut la relancer ensuite.</summary>
    public void Stop()
    {
        _cts?.Cancel();
        _channel?.Dispose();
        _channel = null;
        _cts = null;
        _loopTask = null;
        LatestFrame = null;
        State = TelemetryConnectionState.Disconnected;
    }

    private async Task RunLoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            State = TelemetryConnectionState.Connecting;
            try
            {
                await StreamOnceAsync(token).ConfigureAwait(false);
            }
            catch (RpcException ex) when (ex.StatusCode == StatusCode.Unauthenticated)
            {
                State = TelemetryConnectionState.Unauthenticated;
            }
            catch (RpcException ex) when (ex.StatusCode is StatusCode.Unavailable or StatusCode.ResourceExhausted)
            {
                // Unavailable : jeu non lancé/télémétrie désactivée (cas normal, très
                // fréquent). ResourceExhausted : rafale de mauvaises phrases de passe,
                // la pénalité d'une seconde (voir doc du service) se résorbe d'elle-même.
                State = TelemetryConnectionState.Unavailable;
            }
            catch (RpcException)
            {
                State = TelemetryConnectionState.Unavailable;
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception)
            {
                // Coupure réseau/canal inattendue : jamais fatal, on retente comme les autres cas.
                State = TelemetryConnectionState.Unavailable;
            }

            if (token.IsCancellationRequested) break;
            try
            {
                await Task.Delay(ReconnectDelay, token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task StreamOnceAsync(CancellationToken token)
    {
        _channel?.Dispose();
        _channel = GrpcChannel.ForAddress($"http://{Host}:{Port}");
        var client = new GameTelemetryService.GameTelemetryServiceClient(_channel);

        using var call = client.TelemetryStream(new TelemetryStreamRequest(), BuildMetadata(), cancellationToken: token);
        State = TelemetryConnectionState.Connected;
        await foreach (var frame in call.ResponseStream.ReadAllAsync(token).ConfigureAwait(false))
        {
            LatestFrame = frame;
            FrameReceived?.Invoke(this, frame);
        }
    }

    private Metadata BuildMetadata() => new() { { "authorization", $"Bearer {Passphrase}" } };

    /// <summary>Appuie (ou maintient jusqu'à hold_ms, 10s max côté jeu) une action déclenchable — voir ListTriggerableActionsAsync pour la liste et savoir laquelle accepte un maintien.</summary>
    public async Task<TriggerGameActionResponse> TriggerActionAsync(string actionName, uint? holdMs = null, CancellationToken cancellationToken = default)
    {
        using var channel = GrpcChannel.ForAddress($"http://{Host}:{Port}");
        var client = new GameTelemetryService.GameTelemetryServiceClient(channel);
        var request = new TriggerGameActionRequest { ActionName = actionName };
        if (holdMs is { } ms) request.HoldMs = ms;
        return await client.TriggerGameActionAsync(request, BuildMetadata(), cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Liste les actions que le jeu accepte actuellement de TriggerActionAsync (vide si server.game.telemetry.trigger.actions.enabled est à 0 côté jeu).</summary>
    public async Task<IReadOnlyList<TriggerableAction>> ListTriggerableActionsAsync(CancellationToken cancellationToken = default)
    {
        using var channel = GrpcChannel.ForAddress($"http://{Host}:{Port}");
        var client = new GameTelemetryService.GameTelemetryServiceClient(channel);
        var response = await client.ListTriggerableActionsAsync(new ListTriggerableActionsRequest(), BuildMetadata(), cancellationToken: cancellationToken).ConfigureAwait(false);
        return response.Actions;
    }

    public void Dispose()
    {
        Stop();
    }
}
