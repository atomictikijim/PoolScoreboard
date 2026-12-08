using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PoolScoreboard.Core;
using PoolScoreboard.Core.Persistence;
using PoolScoreboard.Overlay.Diagnostics;
using PoolScoreboard.Overlay.Endpoints;
using PoolScoreboard.Overlay.Security;

namespace PoolScoreboard.Overlay;

/// <summary>
/// Builds and starts the in-process Kestrel server for the OBS overlay pages and the
/// Stream Deck control API. Bound to 127.0.0.1 only — never reachable off the local machine.
/// </summary>
public static class OverlayHost
{
    /// <summary>The port used when a caller does not name one; the app's own choice lives in its settings.</summary>
    public const int Port = OperatorProfile.DefaultOverlayPort;

    /// <summary>
    /// The host with every page and endpoint mapped but not started, so the real routes can be driven in a test
    /// through <c>Microsoft.AspNetCore.TestHost</c>: no socket, no port, nothing to leave behind on a runner. It also
    /// keeps the mapping in one place, so a route added here is served by both <see cref="Start"/> and the tests.
    /// </summary>
    /// <param name="configureWebHost">
    /// Runs against the web host builder before the app is built: <see cref="Start"/> uses it for the address, the
    /// tests for <c>UseTestServer</c>.
    /// </param>
    /// <param name="viewers">
    /// Counts the pages connected to each event stream. The Controller passes its own so the window can show whether
    /// OBS is really watching; a caller with nothing to show passes none, and the streams count nothing.
    /// </param>
    public static WebApplication Build(
        GameManager gameManager,
        Action<IWebHostBuilder>? configureWebHost = null,
        OverlayViewers? viewers = null)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.SetMinimumLevel(LogLevel.Warning);

        // The default providers write to a console this WPF process does not have; this one puts the host's
        // warnings and errors somewhere an operator can read after the fact.
        builder.Logging.AddProvider(new TraceLoggerProvider());

        configureWebHost?.Invoke(builder.WebHost);

        var app = builder.Build();

        // Before the routes: the control API is GETs, so a browser on another page can drive it with an image tag,
        // and the loopback bind does not stop the machine's own browser. See Security/CrossSiteGuard.
        app.UseCrossSiteGuard();

        ScoreboardEndpoints.Map(app, gameManager, viewers);
        CueBallEndpoints.Map(app, gameManager, viewers);
        ControlEndpoints.Map(app, gameManager);

        return app;
    }

    public static IHost Start(GameManager gameManager, int port = Port, OverlayViewers? viewers = null)
    {
        var app = Build(gameManager, webHost => webHost.UseUrls($"http://127.0.0.1:{port}"), viewers);

        // Throws when the port is taken; OverlayHostRunner turns that into a logged warning rather than a
        // startup crash. A host that failed to bind has no listener to clean up, so it is simply dropped.
        app.Start();
        return app;
    }
}
