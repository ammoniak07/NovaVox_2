using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using NAudio.Wave;
using NovaVox.Core;
using NovaVox.Core.Audio;
using NovaVox.Core.Localization;
using NovaVox.Core.Text;
using NovaVox.Core.Tts;

namespace NovaVox.App.Speech;

/// <summary>
/// Synthèse vocale via Piper (moteur neuronal local) — port de
/// Api._speak / _tts_worker / _speak_via_piper / _play_wav_file /
/// _interrupt_speech (app.py). Piper reste un processus externe isolé
/// (comme en Python) : aucune bibliothèque de synthèse embarquée dans le
/// processus NovaVox lui-même.
/// </summary>
public sealed class PiperTtsEngine : IDisposable
{
    /// <summary>Délai (secondes) pendant lequel tout ce qui est reconnu après une lecture reste ignoré (anti-écho).</summary>
    public const double SpeechMuteGraceSeconds = 0.6;

    private sealed record TtsRequest(string Text, string? PiperVoice);

    private readonly BlockingCollection<TtsRequest> _queue = new();
    private readonly Task _workerTask;
    private readonly object _stopLock = new();
    private ManualResetEventSlim? _currentPlaybackStop;

    public string PiperExePath { get; set; } = Path.Combine(NovaVoxPaths.BaseDirectory, "piper", "piper.exe");
    public string PiperVoicesDir { get; set; } = Path.Combine(NovaVoxPaths.BaseDirectory, "piper", "voices");
    public string? DefaultPiperVoice { get; set; }
    public double LengthScale { get; set; } = 1.0;
    public double NoiseScale { get; set; } = 0.667;
    public bool RadioEffectEnabled { get; set; }
    public FrenchNumberStyle NumberStyle { get; set; } = FrenchNumberStyle.France;

    /// <summary>Volume appliqué au signal avant lecture (0.1-1.5) — indépendant du volume système, voir tts_volume côté Python.</summary>
    public double Volume { get; set; } = 1.0;

    public string? OutputDeviceName { get; set; }

    /// <summary>Langue de l'interface, pour les messages d'erreur/diagnostic — voir VoiceOrchestrator.ApplyTtsSettings.</summary>
    public string? Lang { get; set; }

    /// <summary>true pendant qu'un texte est en cours de lecture — à relier à SpeechListener.IsSpeaking pour l'anti-écho.</summary>
    public bool IsSpeaking { get; private set; }

    /// <summary>Ignorer tout ce qui est reconnu jusqu'à cet instant — à relier à SpeechListener.SpeechMuteUntil.</summary>
    public DateTime SpeechMuteUntil { get; private set; } = DateTime.MinValue;

    public event EventHandler<string>? ErrorOccurred;

    /// <summary>Traces internes (pas des erreurs) pour diagnostiquer un problème de synthèse vocale silencieux — voir Réglages/journal système.</summary>
    public event EventHandler<string>? Diagnostic;

    public PiperTtsEngine()
    {
        _workerTask = Task.Run(WorkerLoop);
    }

    /// <summary>
    /// Dépose un texte dans la file d'attente vocale (le rendu se fait sur
    /// le thread dédié). Sans piperVoice, utilise <see cref="DefaultPiperVoice"/>.
    /// </summary>
    public void Speak(string? text, string? piperVoice = null)
    {
        var cleaned = TtsTextSanitizer.StripMarkdownForSpeech((text ?? "").Trim());
        // Star Citizen désigne ses planètes/lunes par "SystemName" + numéro
        // romain (ex. "Nyx I"), que Piper lit comme la lettre "i" plutôt que
        // "un" — on le convertit d'abord en chiffre arabe ("Nyx 1"), puis
        // FrenchNumberExpander ci-dessous le transforme en toutes lettres
        // ("Nyx un") comme pour n'importe quel autre nombre.
        cleaned = RomanNumerals.ExpandForSpeech(cleaned);
        cleaned = FrenchNumberExpander.Expand(cleaned, NumberStyle);
        if (cleaned.Length == 0) return;
        _queue.Add(new TtsRequest(cleaned, piperVoice ?? DefaultPiperVoice));
    }

    /// <summary>Coupe immédiatement la lecture en cours et vide la file d'attente.</summary>
    public void Interrupt()
    {
        while (_queue.TryTake(out _)) { }
        lock (_stopLock) _currentPlaybackStop?.Set();
    }

    private void WorkerLoop()
    {
        foreach (var request in _queue.GetConsumingEnumerable())
        {
            IsSpeaking = true;
            try
            {
                SpeakViaPiper(request.Text, request.PiperVoice);
            }
            catch (Exception e)
            {
                ErrorOccurred?.Invoke(this, e.Message);
            }
            finally
            {
                IsSpeaking = false;
                SpeechMuteUntil = DateTime.UtcNow.AddSeconds(SpeechMuteGraceSeconds);
            }
        }
    }

    private void SpeakViaPiper(string text, string? voiceId)
    {
        if (string.IsNullOrEmpty(voiceId))
            throw new InvalidOperationException(UiLocalization.T(Lang, "tts.error.noVoiceSelected"));
        if (!File.Exists(PiperExePath))
            throw new InvalidOperationException(UiLocalization.T(Lang, "tts.error.piperNotInstalled"));
        var modelPath = Path.Combine(PiperVoicesDir, $"{voiceId}.onnx");
        if (!File.Exists(modelPath))
            throw new InvalidOperationException(string.Format(UiLocalization.T(Lang, "tts.error.voiceNotDownloaded"), voiceId));

        var wavPath = Path.Combine(NovaVoxPaths.BaseDirectory, $"novavox_tts_{Guid.NewGuid():N}.wav");
        try
        {
            Diagnostic?.Invoke(this, string.Format(UiLocalization.T(Lang, "tts.diagnostic.generating"), voiceId, text.Length));
            RunPiperProcess(text, modelPath, wavPath);
            if (!File.Exists(wavPath))
                throw new InvalidOperationException(UiLocalization.T(Lang, "tts.error.generationFailed"));

            var wavSize = new FileInfo(wavPath).Length;
            Diagnostic?.Invoke(this, string.Format(UiLocalization.T(Lang, "tts.diagnostic.audioGenerated"), wavSize));
            if (wavSize == 0)
                throw new InvalidOperationException(UiLocalization.T(Lang, "tts.error.emptyAudio"));

            if (RadioEffectEnabled)
            {
                RadioEffect.ApplyToWavFile(wavPath);
                Diagnostic?.Invoke(this, UiLocalization.T(Lang, "tts.diagnostic.radioEffectApplied"));
            }

            PlayWavFile(wavPath);
        }
        finally
        {
            try
            {
                if (File.Exists(wavPath)) File.Delete(wavPath);
            }
            catch (Exception ex)
            {
                AppLog.Append(NovaVoxPaths.BaseDirectory, $"[Piper] Suppression du fichier audio temporaire échouée ({ex.Message}).", "diagnostic");
            }
        }
    }

    private void RunPiperProcess(string text, string modelPath, string outputWavPath)
    {
        var psi = new ProcessStartInfo
        {
            FileName = PiperExePath,
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardInputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
        };
        psi.ArgumentList.Add("--model");
        psi.ArgumentList.Add(modelPath);
        psi.ArgumentList.Add("--output_file");
        psi.ArgumentList.Add(outputWavPath);
        psi.ArgumentList.Add("--length_scale");
        psi.ArgumentList.Add(LengthScale.ToString(CultureInfo.InvariantCulture));
        psi.ArgumentList.Add("--noise_scale");
        psi.ArgumentList.Add(NoiseScale.ToString(CultureInfo.InvariantCulture));

        using var process = Process.Start(psi)
            ?? throw new InvalidOperationException(UiLocalization.T(Lang, "tts.error.cannotStartPiper"));

        process.StandardInput.Write(text);
        process.StandardInput.Close();

        if (!process.WaitForExit(60_000))
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (Exception ex)
            {
                AppLog.Append(NovaVoxPaths.BaseDirectory, $"[Piper] Échec de l'arrêt forcé du processus après timeout ({ex.Message}).", "diagnostic");
            }
            throw new TimeoutException(UiLocalization.T(Lang, "tts.error.piperTimedOut"));
        }

        if (process.ExitCode != 0)
        {
            var stderr = process.StandardError.ReadToEnd();
            throw new InvalidOperationException($"{string.Format(UiLocalization.T(Lang, "tts.error.generationFailedWithCode"), process.ExitCode)} {stderr}".Trim());
        }
    }

    /// <summary>
    /// Lit le .wav généré via NAudio — WaveOutEvent (MME) sur le
    /// périphérique par défaut (chemin historique, le plus fiable),
    /// DirectSoundOut uniquement quand l'utilisateur a choisi un
    /// périphérique précis (voir AudioDevices, seul DirectSoundOut sait
    /// cibler un périphérique par GUID) — interruptible via
    /// <see cref="Interrupt"/>, équivalent de Api._play_wav_file, gain
    /// appliqué directement sur le PCM (comme apply_mic_gain côté Python)
    /// plutôt que via le volume logiciel de sortie. Le temps d'attente est
    /// borné (durée du clip + marge) : un périphérique de sortie choisi par
    /// l'utilisateur mais mal supporté ne doit jamais bloquer indéfiniment
    /// le fil de synthèse vocale — dans ce cas, on retente une fois sur le
    /// périphérique par défaut plutôt que de rendre toute lecture vocale
    /// silencieuse pour le reste de la session.
    /// </summary>
    /// <summary>Pas de l'enveloppe sonore transmise à la bulle animée (voir SpeechActivity).</summary>
    private const int EnvelopeFrameMs = 30;

    private void PlayWavFile(string wavPath)
    {
        byte[] rawBytes;
        WaveFormat format;
        using (var reader = new WaveFileReader(wavPath))
        {
            format = reader.WaveFormat;
            rawBytes = new byte[reader.Length];
            reader.Read(rawBytes, 0, rawBytes.Length);
        }

        // Piper génère toujours du PCM 16 bits ; on n'applique le gain que
        // dans ce cas plutôt que de risquer de corrompre un format inattendu.
        if (format.BitsPerSample == 16 && Math.Abs(Volume - 1.0) > 0.0001)
            rawBytes = AudioProcessing.ApplyMicGain(rawBytes, Volume);

        var expectedSeconds = format.AverageBytesPerSecond > 0
            ? rawBytes.Length / (double)format.AverageBytesPerSecond
            : 5.0;
        var timeout = TimeSpan.FromSeconds(Math.Max(3.0, expectedSeconds + 3.0));

        var deviceGuid = AudioDevices.ResolveOutputDeviceGuid(OutputDeviceName);

        // Périphérique par défaut : WaveOutEvent (MME), l'implémentation
        // historique qui fonctionnait avant l'ajout du choix de
        // périphérique — DirectSoundOut n'est utilisé QUE quand
        // l'utilisateur a explicitement choisi un périphérique précis
        // (seul DirectSoundOut sait cibler un périphérique par GUID).
        (bool Success, string? Error) result = deviceGuid == Guid.Empty
            ? PlayViaOutput(() => new WaveOutEvent(), UiLocalization.T(Lang, "tts.label.defaultDevice"), rawBytes, format, timeout)
            : PlayViaOutput(() => new DirectSoundOut(deviceGuid), string.Format(UiLocalization.T(Lang, "tts.label.directSoundDevice"), deviceGuid), rawBytes, format, timeout);

        if (!result.Success)
        {
            ErrorOccurred?.Invoke(this, result.Error ?? UiLocalization.T(Lang, "tts.error.unknownPlaybackFailure"));
            if (deviceGuid != Guid.Empty)
            {
                ErrorOccurred?.Invoke(this, UiLocalization.T(Lang, "tts.error.retryingDefaultDevice"));
                var fallback = PlayViaOutput(() => new WaveOutEvent(), UiLocalization.T(Lang, "tts.label.defaultDeviceFallback"), rawBytes, format, timeout);
                if (!fallback.Success)
                    ErrorOccurred?.Invoke(this, string.Format(UiLocalization.T(Lang, "tts.error.defaultDeviceAlsoFailed"), fallback.Error ?? UiLocalization.T(Lang, "tts.error.unknownReason")));
                else
                    Diagnostic?.Invoke(this, UiLocalization.T(Lang, "tts.diagnostic.defaultDeviceSuccess"));
            }
        }
        else
        {
            Diagnostic?.Invoke(this, UiLocalization.T(Lang, "tts.diagnostic.playbackFinishedNormally"));
        }
    }

    /// <returns>(true, null) si la lecture s'est terminée normalement ou a été interrompue via <see cref="Interrupt"/> ; (false, raison) si elle a expiré (délai dépassé) ou a levé une exception — la raison est toujours renvoyée, jamais avalée silencieusement.</returns>
    private (bool Success, string? Error) PlayViaOutput(Func<IWavePlayer> createOutput, string label, byte[] rawBytes, WaveFormat format, TimeSpan timeout)
    {
        Diagnostic?.Invoke(this, string.Format(UiLocalization.T(Lang, "tts.diagnostic.playbackStarting"), label, format, timeout.TotalSeconds.ToString("F1")));
        ManualResetEventSlim? stopRequested = null;
        var speakingRaised = false;
        try
        {
            using var sourceStream = new RawSourceWaveStream(rawBytes, 0, rawBytes.Length, format);
            using var output = createOutput();
            // Bulle affichée avec le son spatialisé : la voix vient du côté de la bulle.
            if (OrbSpatialSound.Enabled && format.Encoding == WaveFormatEncoding.Pcm && format.BitsPerSample == 16)
                output.Init(OrbSpatialSound.Wrap(sourceStream.ToSampleProvider()));
            else
                output.Init(sourceStream);

            using var playbackFinished = new ManualResetEventSlim(false);
            stopRequested = new ManualResetEventSlim(false);
            lock (_stopLock) _currentPlaybackStop = stopRequested;

            output.PlaybackStopped += (_, _) => playbackFinished.Set();
            var stopwatch = Stopwatch.StartNew();
            output.Play();
            if (format.BitsPerSample == 16)
                SpeechActivity.RaiseSpeakingStarted(AudioEnvelope.Compute(rawBytes, format.SampleRate, format.Channels, EnvelopeFrameMs), EnvelopeFrameMs);
            speakingRaised = true;

            var signaled = WaitHandle.WaitAny(new[] { playbackFinished.WaitHandle, stopRequested.WaitHandle }, timeout);
            stopwatch.Stop();
            var expectedMs = format.AverageBytesPerSecond > 0 ? rawBytes.Length * 1000.0 / format.AverageBytesPerSecond : 0;
            Diagnostic?.Invoke(this, string.Format(UiLocalization.T(Lang, "tts.diagnostic.playbackMeasured"), label, stopwatch.ElapsedMilliseconds, expectedMs.ToString("F0")));

            // Vérifié APRÈS l'attente plutôt que juste après Play() : la
            // création du flux audio se fait sur un fil d'arrière-plan
            // démarré par Play(), qui n'a pas forcément eu le temps de créer
            // la session WASAPI sous-jacente au moment où Play() revient.
            var sessionTrace = AudioSessionVolume.ResetToFull();
            if (sessionTrace is not null) Diagnostic?.Invoke(this, sessionTrace);

            if (signaled == WaitHandle.WaitTimeout)
            {
                try { output.Stop(); } catch { /* best effort */ }
                return (false, string.Format(UiLocalization.T(Lang, "tts.error.playbackTimedOut"), timeout.TotalSeconds.ToString("F1"), label));
            }
            if (stopRequested.IsSet) { try { output.Stop(); } catch { /* best effort */ } }
            playbackFinished.Wait(TimeSpan.FromSeconds(2));
            return (true, null);
        }
        catch (Exception ex)
        {
            return (false, $"{ex.GetType().Name} : {ex.Message}");
        }
        finally
        {
            if (speakingRaised) SpeechActivity.RaiseSpeakingStopped();
            lock (_stopLock)
            {
                if (stopRequested is not null && _currentPlaybackStop == stopRequested) _currentPlaybackStop = null;
            }
            stopRequested?.Dispose();
        }
    }

    public void Dispose()
    {
        Interrupt();
        _queue.CompleteAdding();
        try
        {
            _workerTask.Wait(TimeSpan.FromSeconds(2));
        }
        catch (AggregateException)
        {
            // Arrêt normal.
        }
        _queue.Dispose();
    }
}
