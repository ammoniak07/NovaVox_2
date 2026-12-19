using Grpc.Core;
using Sc.Game.Telemetry.V1;

namespace NovaVox.Core.Tests.Telemetry;

/// <summary>
/// Faux GameTelemetryService local (gRPC, h2c) pour tester GameTelemetryClient
/// sans dépendre du vrai jeu — vérifie la phrase de passe comme le service
/// réel (métadonnée "authorization: Bearer &lt;passphrase&gt;"), envoie des
/// frames de test sur TelemetryStream, et répond aux deux autres appels.
/// </summary>
public sealed class FakeGameTelemetryService : GameTelemetryService.GameTelemetryServiceBase
{
    public string ExpectedPassphrase { get; set; } = "test-pass";
    /// <summary>Nombre de frames à envoyer avant de clore le flux normalement — 0 = ne se termine jamais (le test doit annuler lui-même).</summary>
    public int FramesToSend { get; set; } = 3;
    public TimeSpan DelayBetweenFrames { get; set; } = TimeSpan.FromMilliseconds(20);

    private void CheckPassphrase(ServerCallContext context)
    {
        var header = context.RequestHeaders.FirstOrDefault(h => h.Key == "authorization")?.Value;
        if (header != $"Bearer {ExpectedPassphrase}")
            throw new RpcException(new Status(StatusCode.Unauthenticated, "mauvaise phrase de passe"));
    }

    public override async Task TelemetryStream(TelemetryStreamRequest request, IServerStreamWriter<TelemetryStreamResponse> responseStream, ServerCallContext context)
    {
        CheckPassphrase(context);
        for (var i = 0; i < FramesToSend && !context.CancellationToken.IsCancellationRequested; i++)
        {
            await responseStream.WriteAsync(new TelemetryStreamResponse
            {
                Header = new FrameHeader { Sequence = (ulong)i, GameTimeUnixMs = 1000 + i },
                Game = new GameFrame { State = GameState.InGame, MenuOpen = false, GameMode = "SC_Default" },
            });
            if (DelayBetweenFrames > TimeSpan.Zero) await Task.Delay(DelayBetweenFrames, context.CancellationToken);
        }
        if (FramesToSend == 0)
        {
            // Reste ouvert indéfiniment (jusqu'à annulation côté client) : utilisé par les
            // tests qui vérifient la reconnexion après une coupure déclenchée côté test.
            await Task.Delay(Timeout.Infinite, context.CancellationToken);
        }
    }

    public override Task<TriggerGameActionResponse> TriggerGameAction(TriggerGameActionRequest request, ServerCallContext context)
    {
        CheckPassphrase(context);
        return Task.FromResult(new TriggerGameActionResponse
        {
            Status = request.ActionName == "v_unknown_action"
                ? TriggerGameActionStatus.UnknownAction
                : TriggerGameActionStatus.Ok,
        });
    }

    public override Task<ListTriggerableActionsResponse> ListTriggerableActions(ListTriggerableActionsRequest request, ServerCallContext context)
    {
        CheckPassphrase(context);
        var response = new ListTriggerableActionsResponse();
        response.Actions.Add(new TriggerableAction { ActionName = "v_gear_toggle", Category = "flight", Holdable = false });
        response.Actions.Add(new TriggerableAction { ActionName = "v_invoke_ping", Category = "misc", Holdable = true });
        return Task.FromResult(response);
    }
}
