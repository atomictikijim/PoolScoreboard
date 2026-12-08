using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using PoolScoreboard.Core;
using PoolScoreboard.Core.Enums;

namespace PoolScoreboard.Overlay.Tests;

/// <summary>
/// The cross-site guard over HTTP, against the routes it protects. <c>OverlayHttpTests</c> proves the routes answer
/// the app, the Stream Deck and the overlay pages; this proves they also refuse a request a browser makes on some other
/// page's behalf — the fault a GET-based control API has, where any open tab could score a point with an
/// <c>&lt;img&gt;</c> tag. What the headers mean is the browser's job; this asserts the app's reading of them.
/// <para>
/// Each fact checks the state as well as the status: a 403 that still scored the point would pass a status-only test
/// and fail the operator.
/// </para>
/// </summary>
public sealed class CrossSiteGuardTests : IAsyncLifetime
{
    private const string FetchSite = "Sec-Fetch-Site";
    private const string Origin = "Origin";
    private const string ScoreHome = "/api/control/score/home/add";
    private const string ScoreboardState = "/overlay/api/scoreboard/state";

    private GameManager _gameManager = null!;
    private WebApplication _app = null!;
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        _gameManager = new GameManager();
        _gameManager.InitializeGame(GameType.NineBall, RaceToMode.Single);

        _app = OverlayHost.Build(_gameManager, webHost => webHost.UseTestServer());
        await _app.StartAsync();

        _client = _app.GetTestClient();
        _client.Timeout = TimeSpan.FromSeconds(10);
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _app.DisposeAsync();
    }

    [Fact]
    public async Task ACrossSiteFetchCannotScore()
    {
        // What a browser sends for <img src="…/api/control/score/home/add"> on another site's page.
        var response = await Send(HttpMethod.Get, ScoreHome, (FetchSite, "cross-site"), (Origin, "http://example.com"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(0, await HomeScore());
    }

    [Fact]
    public async Task AnotherPageOnThisMachineIsRefusedAsWell()
    {
        // A page on 127.0.0.1:3000 shares a *site* with 127.0.0.1:51234 but not an origin, so fetch metadata calls it
        // same-site, and the guard refuses that as readily as cross-site.
        var response = await Send(HttpMethod.Get, ScoreHome, (FetchSite, "same-site"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(0, await HomeScore());
    }

    [Theory]
    [InlineData("same-origin", null)]
    [InlineData("none", null)]
    [InlineData(null, null)]
    public async Task TheStreamDeckAndTheOperatorsOwnPageStillScore(string? fetchSite, string? origin)
    {
        // same-origin: the app's own page. none: a typed URL or a bookmark. Neither header: the Stream Deck's Website
        // action and every other program on the machine — which is the case the guard must not break.
        var response = await Send(HttpMethod.Get, ScoreHome, (FetchSite, fetchSite), (Origin, origin));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(1, await HomeScore());
    }

    [Fact]
    public async Task AnOlderBrowserIsJudgedByItsOriginInstead()
    {
        // No fetch metadata (browsers before Sec-Fetch-Site). A page from anywhere but loopback is refused ...
        var foreign = await Send(HttpMethod.Get, ScoreHome, (Origin, "http://pool.example.com"));
        Assert.Equal(HttpStatusCode.Forbidden, foreign.StatusCode);
        Assert.Equal(0, await HomeScore());

        // ... while the app's own loopback page is not, and the point really lands.
        var loopback = await Send(HttpMethod.Get, ScoreHome, (Origin, "http://127.0.0.1:51234"));
        Assert.Equal(HttpStatusCode.OK, loopback.StatusCode);
        Assert.Equal(1, await HomeScore());
    }

    [Fact]
    public async Task TheOverlayWriteRoutesAreGuardedTheSameWay()
    {
        // The cue-ball page's routes are POSTs, so they are judged by their verb rather than by the control path.
        var refused = await Post("/overlay/api/cueball/contact", "{\"x\":0.25,\"y\":0.5}", (FetchSite, "cross-site"));
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Null(_gameManager.GetStateSnapshot().CueBallSpin);

        var allowed = await Post("/overlay/api/cueball/contact", "{\"x\":0.25,\"y\":0.5}");
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        Assert.NotNull(_gameManager.GetStateSnapshot().CueBallSpin);
    }

    [Fact]
    public async Task ReadsAreLeftAlone()
    {
        // The state page is a read: no CORS header lets a foreign page see the body, and what it holds is on the
        // stream anyway. Guarding it would only add a way for a legitimately embedded page to go blank.
        var response = await Send(HttpMethod.Get, ScoreboardState, (FetchSite, "cross-site"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private Task<HttpResponseMessage> Send(
        HttpMethod method, string path, params (string Name, string? Value)[] headers) =>
        Post(path, content: null, headers: headers, method: method);

    private async Task<HttpResponseMessage> Post(
        string path, string? content = null, params (string Name, string? Value)[] headers) =>
        await Post(path, content, headers, HttpMethod.Post);

    private async Task<HttpResponseMessage> Post(
        string path, string? content, (string Name, string? Value)[] headers, HttpMethod method)
    {
        using var request = new HttpRequestMessage(method, path);

        if (content is not null)
            request.Content = new StringContent(content, System.Text.Encoding.UTF8, "application/json");

        // A parameter left null is a header the client does not send at all, which is the distinction that matters
        // here: "no Sec-Fetch-Site" is the Stream Deck, not an empty one.
        foreach (var (name, value) in headers)
            if (value is not null)
                request.Headers.Add(name, value);

        return await _client.SendAsync(request);
    }

    private async Task<int> HomeScore() =>
        (await _client.GetFromJsonAsync<JsonElement>(ScoreboardState))
        .GetProperty("home").GetProperty("score").GetInt32();
}
