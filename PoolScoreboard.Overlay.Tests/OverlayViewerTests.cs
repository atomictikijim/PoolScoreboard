using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using PoolScoreboard.Core;
using PoolScoreboard.Core.Enums;

namespace PoolScoreboard.Overlay.Tests;

/// <summary>
/// The pages connected to their event streams, over the real endpoints. This is the evidence the Controller shows as
/// "OBS is watching": the server answering is not it — a browser source that never loaded gets exactly the same
/// answers — so the only honest place to check is the stream connection itself, opened and closed the way OBS opens and
/// closes one.
/// <para>
/// Nothing binds a socket: <see cref="OverlayHost.Build"/> is handed <c>UseTestServer</c>, and the stream is requested
/// with the response headers only, so the request stays open the way a page's does. A count that never comes down is a
/// fault the window would show as a phantom OBS, so the leaving half is asserted as carefully as the joining half.
/// </para>
/// </summary>
public sealed class OverlayViewerTests : IAsyncLifetime
{
    private const string ScoreboardStream = "/overlay/api/scoreboard/stream";
    private const string CueBallStream = "/overlay/api/cueball/stream";

    private GameManager _gameManager = null!;
    private OverlayViewers _viewers = null!;
    private WebApplication _app = null!;
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        _gameManager = new GameManager();
        _gameManager.InitializeGame(GameType.NineBall, RaceToMode.Single);

        _viewers = new OverlayViewers();
        _app = OverlayHost.Build(_gameManager, webHost => webHost.UseTestServer(), _viewers);
        await _app.StartAsync();

        _client = _app.GetTestClient();

        // A hang in CI is worse than a failed assertion: bound every request.
        _client.Timeout = TimeSpan.FromSeconds(10);
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _app.DisposeAsync();
    }

    [Fact]
    public async Task AScoreboardPageIsCountedWhileItsStreamIsOpenAndNotOnceItHasGone()
    {
        var stream = await _client.GetAsync(ScoreboardStream, HttpCompletionOption.ResponseHeadersRead);

        Assert.True(
            await WaitFor(() => _viewers.Scoreboard == 1),
            $"a scoreboard page opened its stream, and the count is {_viewers.Scoreboard}");
        Assert.Equal(0, _viewers.CueBall);

        stream.Dispose();

        Assert.True(
            await WaitFor(() => _viewers.Scoreboard == 0),
            $"the page closed its stream and the count stayed at {_viewers.Scoreboard}, which the window would show " +
            "as an OBS that is not there");
    }

    [Fact]
    public async Task TheCueBallPageIsCountedOnItsOwnAndNotAsAScoreboard()
    {
        var stream = await _client.GetAsync(CueBallStream, HttpCompletionOption.ResponseHeadersRead);

        Assert.True(
            await WaitFor(() => _viewers.CueBall == 1),
            $"a cue-ball page opened its stream, and the count is {_viewers.CueBall}");
        Assert.Equal(0, _viewers.Scoreboard);

        stream.Dispose();

        Assert.True(await WaitFor(() => _viewers.CueBall == 0), $"the cue-ball count stayed at {_viewers.CueBall}");
    }

    [Fact]
    public async Task TwoPagesOfTheSameKindCountTwiceAndOneLeavingDoesNotTakeTheOther()
    {
        var first = await _client.GetAsync(ScoreboardStream, HttpCompletionOption.ResponseHeadersRead);
        var second = await _client.GetAsync(ScoreboardStream, HttpCompletionOption.ResponseHeadersRead);

        Assert.True(await WaitFor(() => _viewers.Scoreboard == 2), $"two pages count {_viewers.Scoreboard}, not 2");

        first.Dispose();

        Assert.True(
            await WaitFor(() => _viewers.Scoreboard == 1),
            $"with one page left the count is {_viewers.Scoreboard}, not 1");

        second.Dispose();

        Assert.True(await WaitFor(() => _viewers.Scoreboard == 0), $"both left, and the count is {_viewers.Scoreboard}");
    }

    /// <summary>
    /// The window is told rather than polling: a change that raised nothing would leave the top bar describing the
    /// pages that were connected when the window opened.
    /// </summary>
    [Fact]
    public async Task EveryJoinAndEveryLeavingIsAnnounced()
    {
        var raised = 0;
        _viewers.Changed += (_, _) => Interlocked.Increment(ref raised);

        var stream = await _client.GetAsync(ScoreboardStream, HttpCompletionOption.ResponseHeadersRead);
        Assert.True(await WaitFor(() => Volatile.Read(ref raised) >= 1), "the join was never announced");

        var joined = Volatile.Read(ref raised);
        stream.Dispose();

        Assert.True(
            await WaitFor(() => Volatile.Read(ref raised) > joined),
            "the page went away and nothing announced it");
    }

    /// <summary>
    /// A count is a request that has not finished yet, and a test server is quick: the count is read again for a few
    /// seconds rather than assumed to be in place by the time the request returned.
    /// </summary>
    private static async Task<bool> WaitFor(Func<bool> condition, int milliseconds = 5000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(milliseconds);
        while (DateTime.UtcNow < deadline)
        {
            if (condition())
                return true;

            await Task.Delay(25);
        }

        return condition();
    }
}
