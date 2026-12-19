using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NovaVox.Core.Telemetry;
using Xunit;

namespace NovaVox.Core.Tests.Telemetry;

/// <summary>
/// Héberge un FakeGameTelemetryService local (Kestrel, h2c, port choisi par
/// l'OS) pour la durée d'un test — un hôte neuf par test (xUnit : une
/// instance de la classe de tests par test, voir IAsyncLifetime) plutôt
/// qu'un hôte partagé, pour ne jamais faire dépendre un test de l'état
/// laissé par un autre (phrase de passe, nombre de frames...).
/// </summary>
public sealed class GameTelemetryClientTests : IAsyncLifetime
{
    private WebApplication? _app;
    private FakeGameTelemetryService? _service;
    private int _port;

    public async Task InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(options =>
        {
            // Port 0 = laisse l'OS choisir un port libre ; Http2 seul, sans TLS (h2c),
            // comme le vrai service du jeu (voir GameTelemetryClient, Http2UnencryptedSupport).
            // Listen(Loopback, 0, ...), pas ListenLocalhost(0, ...) : ce dernier refuse
            // explicitement le port dynamique (il résout "localhost" en plusieurs adresses,
            // ce qui empêcherait de savoir laquelle a reçu le port choisi par l'OS).
            options.Listen(System.Net.IPAddress.Loopback, 0, listenOptions => listenOptions.Protocols = HttpProtocols.Http2);
        });
        builder.Services.AddGrpc();
        builder.Services.AddSingleton<FakeGameTelemetryService>();

        _app = builder.Build();
        _app.MapGrpcService<FakeGameTelemetryService>();
        await _app.StartAsync();

        _service = _app.Services.GetRequiredService<FakeGameTelemetryService>();
        var address = _app.Services.GetRequiredService<Microsoft.AspNetCore.Hosting.Server.IServer>()
            .Features.Get<Microsoft.AspNetCore.Hosting.Server.Features.IServerAddressesFeature>()!
            .Addresses.First();
        _port = new Uri(address).Port;
    }

    public async Task DisposeAsync()
    {
        if (_app is not null) await _app.DisposeAsync();
    }

    private GameTelemetryClient MakeClient(string passphrase = "test-pass") => new()
    {
        Host = "127.0.0.1",
        Port = _port,
        Passphrase = passphrase,
    };

    [Fact]
    public async Task Start_WithCorrectPassphrase_ReachesConnectedAndReceivesFrames()
    {
        _service!.FramesToSend = 5;
        using var client = MakeClient();
        var framesReceived = new List<ulong>();
        var tcs = new TaskCompletionSource();
        client.FrameReceived += (_, frame) =>
        {
            framesReceived.Add(frame.Header.Sequence);
            if (framesReceived.Count >= 5) tcs.TrySetResult();
        };

        client.Start();
        await WaitOrTimeout(tcs.Task);

        Assert.Equal(TelemetryConnectionState.Connected, client.State);
        Assert.Equal(new ulong[] { 0, 1, 2, 3, 4 }, framesReceived);
        Assert.NotNull(client.LatestFrame);
        Assert.Equal(4UL, client.LatestFrame!.Header.Sequence);
    }

    [Fact]
    public async Task Start_WithWrongPassphrase_ReachesUnauthenticated()
    {
        using var client = MakeClient(passphrase: "wrong");
        var tcs = new TaskCompletionSource();
        client.StateChanged += (_, state) =>
        {
            if (state == TelemetryConnectionState.Unauthenticated) tcs.TrySetResult();
        };

        client.Start();
        await WaitOrTimeout(tcs.Task);

        Assert.Equal(TelemetryConnectionState.Unauthenticated, client.State);
    }

    [Fact]
    public async Task Stop_ThenStart_CanReconnectWithUpdatedPassphrase()
    {
        using var client = MakeClient(passphrase: "wrong");
        var unauthenticated = new TaskCompletionSource();
        client.StateChanged += (_, state) =>
        {
            if (state == TelemetryConnectionState.Unauthenticated) unauthenticated.TrySetResult();
        };
        client.Start();
        await WaitOrTimeout(unauthenticated.Task);
        client.Stop();
        Assert.Equal(TelemetryConnectionState.Disconnected, client.State);

        _service!.FramesToSend = 1;
        var connected = new TaskCompletionSource();
        client.StateChanged += (_, state) =>
        {
            if (state == TelemetryConnectionState.Connected) connected.TrySetResult();
        };
        client.Passphrase = "test-pass";
        client.Start();
        await WaitOrTimeout(connected.Task);

        Assert.Equal(TelemetryConnectionState.Connected, client.State);
    }

    [Fact]
    public async Task TriggerActionAsync_KnownAction_ReturnsOk()
    {
        using var client = MakeClient();
        var response = await client.TriggerActionAsync("v_gear_toggle");
        Assert.Equal(Sc.Game.Telemetry.V1.TriggerGameActionStatus.Ok, response.Status);
    }

    [Fact]
    public async Task TriggerActionAsync_UnknownAction_ReturnsUnknownActionStatus()
    {
        using var client = MakeClient();
        var response = await client.TriggerActionAsync("v_unknown_action");
        Assert.Equal(Sc.Game.Telemetry.V1.TriggerGameActionStatus.UnknownAction, response.Status);
    }

    [Fact]
    public async Task ListTriggerableActionsAsync_ReturnsConfiguredActions()
    {
        using var client = MakeClient();
        var actions = await client.ListTriggerableActionsAsync();
        Assert.Equal(2, actions.Count);
        Assert.Contains(actions, a => a.ActionName == "v_gear_toggle" && !a.Holdable);
        Assert.Contains(actions, a => a.ActionName == "v_invoke_ping" && a.Holdable);
    }

    private static async Task WaitOrTimeout(Task task)
    {
        var completed = await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(10)));
        Assert.True(ReferenceEquals(completed, task), "Délai dépassé en attendant l'état/les frames attendus.");
    }
}
