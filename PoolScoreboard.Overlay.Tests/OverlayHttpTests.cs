using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using PoolScoreboard.Core;
using PoolScoreboard.Core.Enums;
using PoolScoreboard.Core.Models;
using PoolScoreboard.Core.Persistence;

namespace PoolScoreboard.Overlay.Tests;

/// <summary>
/// The overlay over HTTP, against the endpoints the app really serves. The guards in
/// <c>PoolScoreboard.Controller.Tests</c> read source text and prove the strings agree; this drives the routes, so a
/// changed status code, content type or payload field fails here instead of being found in OBS. Nothing binds a
/// socket: <see cref="OverlayHost.Build"/> is handed <c>UseTestServer</c>.
/// <para>
/// The payload assertions are written against the pages, not against a hand-kept list: every <c>state.…</c> path the
/// asset reads has to resolve in the JSON, and the asset is read out of this assembly — the same bytes
/// <c>EmbeddedAsset</c> serves — so renaming a DTO property fails with the path the page wanted.
/// </para>
/// </summary>
public sealed class OverlayHttpTests : IAsyncLifetime
{
    /// <summary>A page reading <c>state.home.score</c> needs a <c>home</c> object with a <c>score</c>.</summary>
    private const string ScoreboardState = "/overlay/api/scoreboard/state";

    private const string CueBallState = "/overlay/api/cueball/state";

    private static readonly Regex StatePath = new(@"\bstate\.([A-Za-z0-9_][A-Za-z0-9_.]*)", RegexOptions.Compiled);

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

        // A hang in CI is worse than a failed assertion: bound every request.
        _client.Timeout = TimeSpan.FromSeconds(10);
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _app.DisposeAsync();
    }

    [Theory]
    [InlineData("/overlay/scoreboard", "text/html")]
    [InlineData("/overlay/scoreboard/style.css", "text/css")]
    [InlineData("/overlay/scoreboard/app.js", "application/javascript")]
    [InlineData("/overlay/cueball", "text/html")]
    [InlineData("/overlay/cueball/style.css", "text/css")]
    [InlineData("/overlay/cueball/app.js", "application/javascript")]
    public async Task EveryPageAndAssetIsServedWithItsContentType(string path, string contentType)
    {
        var response = await _client.GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(contentType, response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task TheStatePayloadCarriesEveryPathTheScoreboardPageReads()
    {
        var payload = await GetJson(ScoreboardState);
        var read = PathsReadBy("scoreboard.js");

        Assert.NotEmpty(read);

        var missing = read.Where(path => !TryResolve(payload, path)).ToArray();

        Assert.True(
            missing.Length == 0,
            $"the scoreboard page reads these, but the payload no longer carries them: {string.Join(", ", missing)}");
    }

    [Fact]
    public void EachExtensionTagFollowsItsOwnSidePlayer()
    {
        var markup = AssetText("scoreboard.html");
        var script = AssetText("scoreboard.js");

        // Both tags have to exist and each has to be wired to its own player's flag. The payload guard above
        // only checks that the paths the page asks for resolve in the JSON, so a page reading the other side's
        // flag — or a markup change that lost a tag — would leave one player's extension lit after they called
        // it, or throw on the missing element, and nothing else here would notice.
        Assert.Contains("id=\"homeExtension\"", markup);
        Assert.Contains("id=\"awayExtension\"", markup);
        Assert.Matches(@"homeExtension\.classList\.toggle\('used', state\.home\.shotClockExtensionUsed", script);
        Assert.Matches(@"awayExtension\.classList\.toggle\('used', state\.away\.shotClockExtensionUsed", script);
    }

    [Fact]
    public void TheOverlayScalesAboutItsTopCentreAndNeverPastItsSource()
    {
        var css = AssetText("scoreboard.css");
        var script = AssetText("scoreboard.js");

        // A transform does not grow the page's layout, so the origin decides which way a bigger board grows: at the
        // top left it hangs off the right edge of the browser source and is cropped there.
        Assert.Matches(@"\.stack \{[^}]*transform-origin: top center", css);

        // The same transform is why the requested scale has to be capped against the source's own size; past it,
        // a bigger board is drawn outside the source and cropped rather than shown.
        Assert.Contains("Math.min(requestedScale, fit)", script);
    }

    [Fact]
    public async Task TheSkewAngleReachesThePayloadThePageReads()
    {
        Assert.Equal(
            0,
            (await GetJson(ScoreboardState)).GetProperty("style").GetProperty("skewAngleDegrees").GetInt32());

        _gameManager.SetScoreboardStyle(new ScoreboardStyle { CornerRoundness = 100, SkewAngleDegrees = 6 });

        // The page leans the bar and squares its own ends from this number, and keeps drawing the badges, caps and
        // clock from the roundness beside it — which is why that value has to survive a lean rather than be sent as
        // 0: a skew that never reached the payload is a slider that does nothing in OBS.
        var style = (await GetJson(ScoreboardState)).GetProperty("style");
        Assert.Equal(6, style.GetProperty("skewAngleDegrees").GetInt32());
        Assert.Equal(100, style.GetProperty("cornerRoundness").GetInt32());
    }

    [Fact]
    public async Task TheCentreColoursReachThePayloadThePageReads()
    {
        var defaults = (await GetJson(ScoreboardState)).GetProperty("colors");
        Assert.Equal("#000000", defaults.GetProperty("centerBackground").GetString());
        Assert.Equal("#ffffff", defaults.GetProperty("centerText").GetString());

        _gameManager.SetColorTheme(new ColorTheme { CenterBackground = "#400000", CenterText = "#ffddaa" });

        // The band is the bar showing between the fills and its label sits on it, so both have to travel: the page
        // paints one from `--bg-center` and the other from `--text-center`, and neither is a side's colour.
        var colors = (await GetJson(ScoreboardState)).GetProperty("colors");
        Assert.Equal("#400000", colors.GetProperty("centerBackground").GetString());
        Assert.Equal("#ffddaa", colors.GetProperty("centerText").GetString());

        // And each variable the page sets has to be the one the sheet reads, spelled the same: a payload that arrives
        // under a name nothing styles is a colour picker that does nothing on screen.
        var css = AssetText("scoreboard.css");
        var script = AssetText("scoreboard.js");
        Assert.Contains("setProperty('--bg-center', colors.centerBackground)", script);
        Assert.Contains("setProperty('--text-center', colors.centerText)", script);
        Assert.Matches(@"(?s)\.pill \{[^}]*background: var\(--bg-center", css);
        Assert.Matches(@"(?s)\.center-label \{[^}]*color: var\(--text-center", css);
    }

    [Fact]
    public async Task TheGradientAngleAndDepthReachThePayloadThePageReads()
    {
        var css = AssetText("scoreboard.css");
        var script = AssetText("scoreboard.js");

        var defaults = (await GetJson(ScoreboardState)).GetProperty("style");
        Assert.Equal(180, defaults.GetProperty("gradientAngleDegrees").GetInt32());
        Assert.Equal(50, defaults.GetProperty("gradientDepthPercent").GetInt32());

        // The light's colour is a theme colour rather than a style number, and white is the lift the fills had before it
        // could be coloured: a default that shipped as anything else would repaint every existing setup's bar.
        var lightDefaults = (await GetJson(ScoreboardState)).GetProperty("colors");
        Assert.Equal("#ffffff", lightDefaults.GetProperty("homeLight").GetString());
        Assert.Equal("#ffffff", lightDefaults.GetProperty("awayLight").GetString());

        _gameManager.SetScoreboardStyle(new ScoreboardStyle { GradientAngleDegrees = 300, GradientDepthPercent = 80 });

        var style = (await GetJson(ScoreboardState)).GetProperty("style");
        Assert.Equal(300, style.GetProperty("gradientAngleDegrees").GetInt32());
        Assert.Equal(80, style.GetProperty("gradientDepthPercent").GetInt32());

        // Both halves take that one direction, so the bar reads as lit by one light rather than each side being lit on
        // its own; and the depth has to scale the ramp's stops rather than being ignored, or its slider does nothing.
        // On the fill layer of each side, which is where the three stops live (see the seam guards below).
        Assert.Matches(@"\.side-home::after \{[^}]*linear-gradient\(var\(--gradient-angle", css);
        Assert.Matches(@"\.side-away::after \{[^}]*linear-gradient\(var\(--gradient-angle", css);
        Assert.Contains("setProperty('--gradient-angle'", script);

        // The bar's rim takes that same light. Left on the top edge, a light turned onto a side leaves a highlight along
        // the top and the bar is lit from two directions at once. The page publishes one shadow list of the edges the
        // ramp's bright end faces — all four exist, so no quarter-turn loses its rim — and the pill's own fallback is the
        // top edge alone, which is what it was before the angle was the operator's choice.
        // Above the fills, not beneath them: an inset shadow on the pill paints under its children, so the halves' fills
        // covered the rim and only the centre band's slice of it ever showed — the light turned while the edge the eye
        // could see stayed where it was.
        // One hairline, so one colour. The fills have a light each, but home's fill ends at the band's left edge and
        // away's begins at its right, so the fills never meet: a rim split between them would change colour over the
        // bar's middle, which is a position rather than a boundary. It takes the two lights mixed instead.
        Assert.Matches(@"(?s)\.pill::after \{[^}]*z-index: 2[^}]*var\(--rim, inset 0 1px 0", css);
        Assert.DoesNotMatch(@"\.pill::before", css);
        Assert.DoesNotMatch(@"(?s)\.pill \{[^}]*var\(--rim", css);
        Assert.Contains("setProperty('--rim'", script);
        Assert.Contains("rgba(${rimLight.r}, ${rimLight.g}, ${rimLight.b}", script);
        Assert.Contains("Math.round((lightHome.r + lightAway.r) / 2)", script);
        foreach (var edge in new[] { "inset 0 1px 0", "inset 0 -1px 0", "inset 1px 0 0", "inset -1px 0 0" })
            Assert.Contains(edge, script);

        // And the angle has to drive it rather than be read and thrown away.
        Assert.Contains("Math.cos(radians)", script);
        Assert.Contains("Math.sin(radians)", script);

        // One 0.25 shared out between the lit edges, not 0.25 apiece: the two weights sum above 1 off an axis, so
        // per-edge shares made a diagonal light brighter than a square-on one.
        Assert.Contains("0.25 * weight / lit", script);

        // All four stops hang off that one number. Asserted per stop rather than as "the string is somewhere in the
        // file", which the other half's copy would satisfy while this half kept a hardcoded percentage.
        // The light end takes that half's own light and the dark end stays neutral: the lift is per half, and the shadow
        // under them is the absence of light rather than a tint of anything.
        Assert.Matches(@"lighter\(colors\.homeBackground, 36 \* depth, lightHome\)", script);
        Assert.Matches(@"lighter\(colors\.awayBackground, 36 \* depth, lightAway\)", script);
        Assert.Matches(@"shade\(colors\.homeBackground, -44 \* depth\)", script);
        Assert.Matches(@"shade\(colors\.awayBackground, -44 \* depth\)", script);
    }

    [Fact]
    public async Task EachHalfsLightReachesThePageAndItsOwnStretchOfTheRim()
    {
        var script = AssetText("scoreboard.js");

        _gameManager.SetColorTheme(new ColorTheme { HomeLight = "#ffb066", AwayLight = "#66b0ff" });

        var colors = (await GetJson(ScoreboardState)).GetProperty("colors");
        Assert.Equal("#ffb066", colors.GetProperty("homeLight").GetString());
        Assert.Equal("#66b0ff", colors.GetProperty("awayLight").GetString());

        // The page reads both and hands each to its own half's fill.
        Assert.Contains("parseHex(colors.homeLight)", script);
        Assert.Contains("parseHex(colors.awayLight)", script);

        // And white has to stay the neutral lift: adding a full white is the arithmetic the hardcoded shade did, which is
        // what keeps an untouched theme's bar the one it shipped with.
        Assert.Matches(@"(?s)function lighter\(hex, percent, light\) \{.*?base\.r \+ amount \* light\.r / 255", script);
    }

    [Fact]
    public void TheSkewSquaresOnlyTheBarsOwnEnds()
    {
        var css = AssetText("scoreboard.css");
        var script = AssetText("scoreboard.js");

        // The ends squared are the bar's own, and only those: `--radius-scale` keeps coming from the operator's
        // roundness, so the score badges, the end caps and the clock stay as round as they were while it leans, and the
        // bar's own ends take `--end-scale` — that same number until a lean sets it to 0.
        Assert.Matches(@"(?s)\.pill \{[^}]*border-radius: calc\(42px \* var\(--end-scale", css);
        Assert.Contains("--radius-scale', String(style.cornerRoundness / 100)", script);
        Assert.Contains("'--end-scale', style.skewAngleDegrees === 0", script);

        // And the angle the operator set has to reach that variable, or the lean never moves.
        Assert.Contains("style.skewAngleDegrees", script);
        Assert.Contains("setProperty('--skew'", script);

        // One geometry rather than two: nothing branches on a `skewed` class, so the upright bar is the zero-angle
        // case of the leaning one and a change to the seam cannot leave the upright bar behind.
        Assert.DoesNotContain(".skewed", css);
        Assert.DoesNotContain("'skewed'", script);
    }

    [Fact]
    public void TheShootersRingIsSquareWhereTheCapIsTheEndOfTheBar()
    {
        var css = AssetText("scoreboard.css");
        var script = AssetText("scoreboard.js");

        // The ring curves to its own element's radius, so a side rounded on its outer edge drew that corner 34px inside
        // the bar — at the cap's straight side rather than the bar's end. The stroke bowed away from the fill and the
        // cap's black showed between the two. With the caps hidden the side does reach the bar's end, so that is the one
        // case that rounds; the plain rules are square.
        // Anchored to the line start, or `.caps-hidden .side-home {` would satisfy the plain rule's pattern too.
        Assert.Matches(@"(?ms)^\.side-home \{[^}]*border-radius: 0;", css);
        Assert.Matches(@"(?ms)^\.side-away \{[^}]*border-radius: 0;", css);
        Assert.DoesNotMatch(@"(?ms)^\.side-home \{[^}]*border-radius: calc\(", css);
        Assert.DoesNotMatch(@"(?ms)^\.side-away \{[^}]*border-radius: calc\(", css);

        Assert.Matches(
            @"(?s)\.caps-hidden \.side-home \{[^}]*border-radius: calc\(42px \* var\(--end-scale, 1\)\) 0 0 calc\(42px \* var\(--end-scale, 1\)\);",
            css);
        Assert.Matches(
            @"(?s)\.caps-hidden \.side-away \{[^}]*border-radius: 0 calc\(42px \* var\(--end-scale, 1\)\) calc\(42px \* var\(--end-scale, 1\)\) 0;",
            css);

        // And the class those rules hang on is the page's own cap switch, or the corner would round with the caps on.
        Assert.Contains("classList.toggle('caps-hidden'", script);
    }

    [Fact]
    public void TheSeamIsCutRatherThanTransformedSoTheShooterRingStaysOnTheBar()
    {
        var markup = AssetText("scoreboard.html");
        var css = AssetText("scoreboard.css");
        var script = AssetText("scoreboard.js");

        // A transform across the bands leaned the bar's outer ends with the seam: the fill left a wedge of bar colour
        // in each corner, and the shooter's ring — an inset shadow, so it follows its own side's box — came out with a
        // cut corner. The seam is a clip on each half instead, which keeps those outer edges vertical.
        Assert.Matches(@"(?s)\.side-home \{[^}]*clip-path: polygon\(0 0, calc\(100% - var\(--seam", css);
        Assert.Matches(@"(?s)\.side-away \{[^}]*clip-path: polygon\(calc\(0% - var\(--seam", css);
        Assert.DoesNotContain("transform: skewX", css);

        // The fill has to reach the seam, which a background cannot: it cannot paint outside its own box, so the strip
        // between the box's edge and the slant showed the bar's black, and that wedge read as the centre band lying
        // over the side rather than leaning with it. The fill is a layer of its own that overhangs the seam side and is
        // clipped with the side it belongs to, which is what makes the centre band's edges the two fills' slants.
        Assert.Matches(@"(?s)\.side::after \{[^}]*z-index: -1", css);
        Assert.Matches(@"(?s)\.side-home::after \{[^}]*right: calc\(-1 \* var\(--seam-pad", css);
        Assert.Matches(@"(?s)\.side-away::after \{[^}]*left: calc\(-1 \* var\(--seam-pad", css);
        Assert.Matches(@"(?s)\.side-home::after \{[^}]*linear-gradient\(var\(--gradient-angle", css);

        // And the side itself must not carry that fill any more: a background there would be cut back to the box again
        // and the wedge would be back beside the layer that reaches the seam.
        Assert.DoesNotMatch(@"(?s)\.side-home \{[^}]*background:", css);
        Assert.DoesNotMatch(@"(?s)\.side-away \{[^}]*background:", css);
        // A flat finish is the depth at 0, where the three stops collapse onto the side's own colour, rather than a
        // second copy of the fill: one gradient rule, and no class to keep in step with the flag that greys the sliders.
        Assert.DoesNotContain("flat-finish", css);
        Assert.Contains("state.style.glossyFinish ? state.style.gradientDepthPercent / 100 : 0", script);

        // The ring is a layer of its own, clipped with the side it belongs to, and gives up its seam edge to the one
        // line the centre band draws across it — without that the glow reads as a bracket open along the seam.
        Assert.Contains("<div class=\"center\" id=\"scoreCentre\">", markup);
        Assert.Matches(@"(?s)\.shooter-glow \.side\.active::before \{[^}]*border-radius: inherit", css);
        Assert.Matches(@"(?s)\.shooter-glow \.side-home\.active::before \{[^}]*border: 3px solid var\(--accent-home", css);
        Assert.Matches(@"(?s)\.shooter-glow \.side-away\.active::before \{[^}]*border: 3px solid var\(--accent-away", css);
        // The line turns against the clips' seam, not with it: a positive `--seam` leans the seam top left to bottom
        // right, while turning a vertical line by the same CSS angle leans it the other way. Turned with it, the line
        // crossed the seam at mid height and its top half sat under the away half's fill — the glow line the skew kept
        // appearing to clip.
        Assert.Matches(@"(?s)\.center\.glow-home::before[^{]*\{[^}]*rotate\(calc\(-1 \* var\(--skew", css);

        // The line has to straddle the seam, and only the half-width margin does that: with `left: 0` the box's edge
        // lands on the seam, so carrying the offset in the transform instead shifted the line a half-width into the
        // band and left a 1.5px strip of it between the line and the fill — the gap the indicator had, back again.
        Assert.Matches(@"(?s)\.center\.glow-home::before \{[^}]*margin-left: -1\.5px", css);
        Assert.Matches(@"(?s)\.center\.glow-away::before \{[^}]*margin-right: -1\.5px", css);

        // And it has to paint over both halves, or the later sibling's fill eats the half of the line on its side.
        Assert.Matches(@"(?s)\.center \{[^}]*z-index: 1", css);

        // The shooter's triangle turns with that line about the middle of its own base, which is where the two meet: its
        // base is a stretch of the line, so the indicator merges with the glow instead of floating clear of it. A level
        // base against a leaning line parts from it widest at the base's ends, which is the gap a skew opened.
        Assert.Matches(@"(?s)\.shooter-pointer \{[^}]*rotate\(calc\(-1 \* var\(--skew", css);
        Assert.Matches(@"(?s)\.shooter-pointer-home \{[^}]*transform-origin: 100% 50%", css);
        Assert.Matches(@"(?s)\.shooter-pointer-away \{[^}]*transform-origin: 0% 50%", css);

        // And its base sits on the band's edge, where the line is: a margin there is the gap this closes.
        Assert.DoesNotMatch(@"(?s)\.shooter-pointer-(?:home|away) \{[^}]*margin-", css);

        // The ring is clipped with the side it sits in, so its box has to reach past the seam side of the cut and give
        // up the border there; without either, the top and bottom lines stop short of the seam and it reads open.
        Assert.Matches(@"(?s)\.shooter-glow \.side-home\.active::before \{[^}]*border-right-width: 0", css);
        Assert.Matches(@"(?s)\.shooter-glow \.side-away\.active::before \{[^}]*border-left-width: 0", css);
        Assert.Matches(@"(?s)\.shooter-glow \.side-home\.active::before \{[^}]*inset: 0 calc\(-1 \* var\(--seam-pad", css);

        // Each half's line hangs on its own edge of the centre band. Drawn on the left edge for both, the away half's
        // line sat beside the half that was not shooting, which looks like the glow leaking across the seam.
        Assert.Matches(@"(?s)\.center\.glow-home::before \{[^}]*left: 0", css);
        Assert.Matches(@"(?s)\.center\.glow-away::before \{[^}]*right: 0", css);

        // Half the bar's height times tan of the angle: the clips, the ring and that line all read it from here.
        Assert.Contains("Math.tan((style.skewAngleDegrees * Math.PI) / 180)", script);
        Assert.Contains("setProperty('--seam'", script);
        Assert.Contains("setProperty('--seam-pad'", script);
        Assert.Contains("scoreCentre.classList.toggle('glow-home'", script);
    }

    [Fact]
    public async Task TheCueBallPayloadCarriesEveryPathTheCueBallPageReads()
    {
        var payload = await GetJson(CueBallState);
        var read = PathsReadBy("cueball.js");

        Assert.NotEmpty(read);

        var missing = read.Where(path => !TryResolve(payload, path)).ToArray();

        Assert.True(
            missing.Length == 0,
            $"the cue-ball page reads these, but the payload no longer carries them: {string.Join(", ", missing)}");
    }

    [Theory]
    [InlineData("/overlay/api/scoreboard/stream", "scoreboard.js")]
    [InlineData("/overlay/api/cueball/stream", "cueball.js")]
    public async Task TheFirstFrameOfTheStreamCarriesThePayloadThePageReads(string streamPath, string asset)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var response = await _client.GetAsync(
            streamPath,
            HttpCompletionOption.ResponseHeadersRead,
            timeout.Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/event-stream", response.Content.Headers.ContentType?.MediaType);

        // The page gets its first picture from this frame, not from the snapshot route: EventSource only ever sees
        // what the stream sends, so a payload that resolves on /state and not here is still a blank overlay.
        var payload = FramePayload(await ReadFirstFrame(response, timeout.Token));

        var read = PathsReadBy(asset);
        Assert.NotEmpty(read);

        var missing = read.Where(path => !TryResolve(payload, path)).ToArray();

        Assert.True(
            missing.Length == 0,
            $"the first frame of {streamPath} does not carry what the page reads: {string.Join(", ", missing)}");
    }

    [Fact]
    public async Task AControlCallPushesTheNextStateOnTheOpenStream()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var response = await _client.GetAsync(
            "/overlay/api/scoreboard/stream",
            HttpCompletionOption.ResponseHeadersRead,
            timeout.Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        await using var body = await response.Content.ReadAsStreamAsync(timeout.Token);
        var frames = new EventFrames(body);

        var before = HomeScore(FramePayload(await frames.ReadFrameAsync(timeout.Token)));

        (await _client.GetAsync("/api/control/score/home/add")).EnsureSuccessStatusCode();

        // Without this the page shows the score from connect time until something forces a reload: the route that
        // changes state and the frame that reaches OBS are wired together only by GameStateChanged.
        var after = HomeScore(FramePayload(await frames.ReadFrameAsync(timeout.Token)));

        Assert.Equal(before + 1, after);
    }

    [Fact]
    public async Task TheControlApiMovesTheStateThePagesRender()
    {
        var before = HomeScore(await GetJson(ScoreboardState));

        (await _client.GetAsync("/api/control/score/home/add")).EnsureSuccessStatusCode();

        Assert.Equal(before + 1, HomeScore(await GetJson(ScoreboardState)));
    }

    [Fact]
    public async Task TheShotClockRoutesStartAndClearTheClockThePageCountsDown()
    {
        (await _client.GetAsync("/api/control/shotclock/start")).EnsureSuccessStatusCode();

        var started = await GetJson(ScoreboardState);
        var endsAt = started.GetProperty("shotClockEndsAt");

        // The page counts down from this instant on its own, so a deadline in the past would show 0:00 for the
        // whole shot, and a value it cannot parse would leave the clock stuck at whatever it last read.
        Assert.Equal(JsonValueKind.String, endsAt.ValueKind);
        Assert.True(
            DateTimeOffset.TryParse(
                endsAt.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var deadline),
            $"the page cannot parse {endsAt.GetString()} as a deadline");
        Assert.True(deadline > DateTimeOffset.UtcNow, "the deadline is already past");
        Assert.Equal(GameState.DefaultShotClockSeconds, started.GetProperty("shotClockSeconds").GetInt32());

        (await _client.GetAsync("/api/control/shotclock/clear")).EnsureSuccessStatusCode();

        var cleared = await GetJson(ScoreboardState);
        Assert.Equal(JsonValueKind.Null, cleared.GetProperty("shotClockEndsAt").ValueKind);
    }

    [Fact]
    public async Task ThePauseAndResumeRoutesHoldTheClock_AndGiveItBackFromWhereItStopped()
    {
        (await _client.GetAsync("/api/control/shotclock/start")).EnsureSuccessStatusCode();

        (await _client.GetAsync("/api/control/shotclock/pause")).EnsureSuccessStatusCode();

        var paused = await GetJson(ScoreboardState);

        // The page draws a held clock from this number instead of from a deadline: no deadline means nothing is
        // counting, and the number is what a resume will count down from.
        Assert.Equal(JsonValueKind.Null, paused.GetProperty("shotClockEndsAt").ValueKind);
        var held = paused.GetProperty("shotClockPausedSeconds").GetDouble();
        Assert.InRange(held, 0, GameState.DefaultShotClockSeconds);

        (await _client.GetAsync("/api/control/shotclock/resume")).EnsureSuccessStatusCode();

        var resumed = await GetJson(ScoreboardState);
        Assert.Equal(JsonValueKind.Null, resumed.GetProperty("shotClockPausedSeconds").ValueKind);
        Assert.NotEqual(JsonValueKind.Null, resumed.GetProperty("shotClockEndsAt").ValueKind);
    }

    [Fact]
    public async Task TheShotClockExtensionMovesTheDeadlineOnceForEachShooter()
    {
        (await _client.GetAsync("/api/control/shotclock/start")).EnsureSuccessStatusCode();
        var started = ShotClockDeadline(await GetJson(ScoreboardState));

        (await _client.GetAsync("/api/control/shotclock/extension")).EnsureSuccessStatusCode();
        var extended = ShotClockDeadline(await GetJson(ScoreboardState));

        // The page counts down from the deadline, so an extension has to move that instant forward by exactly the
        // extension length — not start the shot over, which would hand back the time already spent.
        Assert.Equal(GameState.DefaultShotClockExtensionSeconds, (extended - started).TotalSeconds);

        (await _client.GetAsync("/api/control/shotclock/extension")).EnsureSuccessStatusCode();
        Assert.Equal(extended, ShotClockDeadline(await GetJson(ScoreboardState)));

        // The other player still has theirs: the shooter change restarts the clock, and this extension adds to the
        // fresh deadline.
        (await _client.GetAsync("/api/control/shooter/toggle")).EnsureSuccessStatusCode();
        var restarted = ShotClockDeadline(await GetJson(ScoreboardState));

        (await _client.GetAsync("/api/control/shotclock/extension")).EnsureSuccessStatusCode();
        Assert.Equal(
            GameState.DefaultShotClockExtensionSeconds,
            (ShotClockDeadline(await GetJson(ScoreboardState)) - restarted).TotalSeconds);
    }

    [Fact]
    public async Task TheExtensionTagSaysWhichSideHasAlreadyCalledTheirs()
    {
        var fresh = await GetJson(ScoreboardState);
        Assert.False(fresh.GetProperty("home").GetProperty("shotClockExtensionUsed").GetBoolean());
        Assert.False(fresh.GetProperty("away").GetProperty("shotClockExtensionUsed").GetBoolean());

        (await _client.GetAsync("/api/control/shotclock/start")).EnsureSuccessStatusCode();
        (await _client.GetAsync("/api/control/shotclock/extension")).EnsureSuccessStatusCode();

        var called = await GetJson(ScoreboardState);

        // The tag exists to say which player can still take one, so a flag that never reached the payload — or
        // reached the other side — is the whole feature being wrong rather than a cosmetic miss.
        Assert.True(called.GetProperty("home").GetProperty("shotClockExtensionUsed").GetBoolean());
        Assert.False(called.GetProperty("away").GetProperty("shotClockExtensionUsed").GetBoolean());

        (await _client.GetAsync("/api/control/rack/new")).EnsureSuccessStatusCode();

        // A new rack hands both of them one back, and the tags have to follow the same rule Core applies.
        var rack = await GetJson(ScoreboardState);
        Assert.False(rack.GetProperty("home").GetProperty("shotClockExtensionUsed").GetBoolean());
        Assert.False(rack.GetProperty("away").GetProperty("shotClockExtensionUsed").GetBoolean());
    }

    [Fact]
    public async Task TheShotClockDisplayModeReachesThePayloadThePageReads()
    {
        Assert.Equal("Time", (await GetJson(ScoreboardState)).GetProperty("shotClockDisplay").GetString());

        _gameManager.SetShotClockDisplay(ShotClockDisplay.Line);

        // The page picks which of its two drawings to show from this, so a mode that never reached the payload would
        // leave the operator's toggle doing nothing on the overlay.
        Assert.Equal("Line", (await GetJson(ScoreboardState)).GetProperty("shotClockDisplay").GetString());
    }

    [Fact]
    public async Task TheUndoRouteTakesBackMoreThanAPoint()
    {
        (await _client.GetAsync("/api/control/shooter/toggle")).EnsureSuccessStatusCode();
        Assert.False((await GetJson(ScoreboardState)).GetProperty("homeIsCurrentShooter").GetBoolean());

        (await _client.GetAsync("/api/control/score/undo")).EnsureSuccessStatusCode();

        // The Stream Deck's single undo button follows the operator's key: a wrong shooter is taken back the way the
        // last point is.
        Assert.True((await GetJson(ScoreboardState)).GetProperty("homeIsCurrentShooter").GetBoolean());
    }

    [Fact]
    public async Task TheStaleCueReachesThePayloadBothPagesRead()
    {
        Assert.False((await GetJson(ScoreboardState)).GetProperty("staleCueEnabled").GetBoolean());
        Assert.False((await GetJson(CueBallState)).GetProperty("staleCueEnabled").GetBoolean());

        _gameManager.SetStaleCue(true);

        // The pages only mark themselves when this arrives, and only learn it from a frame: a cue that never reached
        // their payload would leave a dead overlay looking live forever. The cue-ball page's payload carried none of
        // the look settings until now, which is why the ball froze with nothing to say it had.
        Assert.True((await GetJson(ScoreboardState)).GetProperty("staleCueEnabled").GetBoolean());
        Assert.True((await GetJson(CueBallState)).GetProperty("staleCueEnabled").GetBoolean());
    }

    /// <summary>
    /// The cue-ball page's own half of the cue, read from the bytes it is served: the badge that says why, the rule
    /// that dims the ball under the class the script sets, and the wire that starts the wait on an error. The page runs
    /// its own stream, so none of this is shared with the scoreboard's — a sheet rule with no element, or a flag read
    /// and never acted on, is a page that freezes in silence.
    /// </summary>
    [Fact]
    public void TheCueBallPageCuesItsOwnDeadStream()
    {
        Assert.Contains("SIGNAL LOST", AssetText("cueball.html"));
        Assert.Matches(@"(?s)body\.stale \.stage \{[^}]*brightness", AssetText("cueball.css"));
        Assert.Contains("state.staleCueEnabled === true", AssetText("cueball.js"));
        Assert.Contains("source.onerror = () => scheduleStaleCue(source);", AssetText("cueball.js"));
    }

    private static DateTimeOffset ShotClockDeadline(JsonElement state) =>
        DateTimeOffset.Parse(
            state.GetProperty("shotClockEndsAt").GetString()!,
            CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind);

    [Fact]
    public async Task TheCueBallPageCanPlaceTheContactPoint()
    {
        (await _client.PostAsJsonAsync("/overlay/api/cueball/contact", new { x = 0.25, y = 0.75 }))
            .EnsureSuccessStatusCode();

        var payload = await GetJson("/overlay/api/cueball/state");

        // The property names in this request and this payload are what cueball.js sends and reads.
        Assert.Equal(0.25, payload.GetProperty("x").GetDouble(), 3);
        Assert.Equal(0.75, payload.GetProperty("y").GetDouble(), 3);
    }

    // Every /api/control route, read back through the payload the pages render. A Stream Deck button has no screen
    // to check itself against, so an effect that is absent, on the wrong side or the wrong sign has to fail here.

    [Theory]
    [InlineData("/api/control/score/home/add", true, 1)]
    [InlineData("/api/control/score/away/add", false, 1)]
    [InlineData("/api/control/score/home/subtract", true, -1)]
    [InlineData("/api/control/score/away/subtract", false, -1)]
    public async Task EachScoreControlMovesOnlyTheSideItNames(string path, bool home, int delta)
    {
        // Both sides start on one, so a no-op, a flipped sign and the wrong side are all distinguishable.
        _gameManager.AddPoint(isPlayer1: true);
        _gameManager.AddPoint(isPlayer1: false);

        (await _client.GetAsync(path)).EnsureSuccessStatusCode();

        var state = await GetJson(ScoreboardState);
        Assert.Equal(1 + (home ? delta : 0), PlayerScore(state, isHome: true));
        Assert.Equal(1 + (home ? 0 : delta), PlayerScore(state, isHome: false));
    }

    [Fact]
    public async Task UndoRemovesThePointTheScoreboardShowsLast()
    {
        _gameManager.AddPoint(isPlayer1: true);
        _gameManager.AddPoint(isPlayer1: true);
        _gameManager.AddPoint(isPlayer1: false);

        (await _client.GetAsync("/api/control/score/undo")).EnsureSuccessStatusCode();

        var afterOne = await GetJson(ScoreboardState);
        Assert.Equal(2, PlayerScore(afterOne, isHome: true));
        Assert.Equal(0, PlayerScore(afterOne, isHome: false)); // the away point was last, not a home one

        (await _client.GetAsync("/api/control/score/undo")).EnsureSuccessStatusCode();

        Assert.Equal(1, PlayerScore(await GetJson(ScoreboardState), isHome: true));
    }

    [Fact]
    public async Task TheShooterControlFlipsTheSideThePageHighlights()
    {
        var before = (await GetJson(ScoreboardState)).GetProperty("homeIsCurrentShooter").GetBoolean();

        (await _client.GetAsync("/api/control/shooter/toggle")).EnsureSuccessStatusCode();
        Assert.Equal(!before, (await GetJson(ScoreboardState)).GetProperty("homeIsCurrentShooter").GetBoolean());

        (await _client.GetAsync("/api/control/shooter/toggle")).EnsureSuccessStatusCode();
        Assert.Equal(before, (await GetJson(ScoreboardState)).GetProperty("homeIsCurrentShooter").GetBoolean());
    }

    [Theory]
    [InlineData("/api/control/balls/home/solids", true, "Solids")]
    [InlineData("/api/control/balls/home/stripes", true, "Stripes")]
    [InlineData("/api/control/balls/away/solids", false, "Solids")]
    [InlineData("/api/control/balls/away/stripes", false, "Stripes")]
    public async Task EachBallGroupControlAssignsTheGroupAndItsComplement(string path, bool home, string group)
    {
        // Groups exist only in 8-ball, and the app opens on 9-ball.
        _gameManager.InitializeGame(GameType.EightBall, RaceToMode.Single);

        (await _client.GetAsync(path)).EnsureSuccessStatusCode();

        var state = await GetJson(ScoreboardState);

        Assert.Equal(group, PlayerGroup(state, isHome: home));
        Assert.Equal(group == "Solids" ? "Stripes" : "Solids", PlayerGroup(state, isHome: !home));
    }

    [Fact]
    public async Task TheBallRouteStopsTheClockWhenItPocketsTheMoneyBall()
    {
        // The fixture's match is 9-ball, where the 9 is the money ball.
        (await _client.GetAsync("/api/control/shotclock/start")).EnsureSuccessStatusCode();
        Assert.NotEqual(JsonValueKind.Null, (await GetJson(ScoreboardState)).GetProperty("shotClockEndsAt").ValueKind);

        (await _client.GetAsync("/api/control/balls/9/toggle")).EnsureSuccessStatusCode();

        // The page draws the clock only while a deadline arrives, so a stop it can see is a null deadline: a track
        // left counting down would be timing a rack that is already over.
        Assert.Equal(JsonValueKind.Null, (await GetJson(ScoreboardState)).GetProperty("shotClockEndsAt").ValueKind);
    }

    [Fact]
    public async Task TheBallTogglePocketsTheBallAndUnpocketsItAgain()
    {
        (await _client.GetAsync("/api/control/balls/5/toggle")).EnsureSuccessStatusCode();

        Assert.Equal(new[] { 5 }, PocketedBalls(await GetJson(ScoreboardState)));

        (await _client.GetAsync("/api/control/balls/5/toggle")).EnsureSuccessStatusCode();

        Assert.Empty(PocketedBalls(await GetJson(ScoreboardState)));
    }

    [Fact]
    public async Task ABallNumberOutsideTheRackIsRejected()
    {
        var response = await _client.GetAsync("/api/control/balls/16/toggle");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(PocketedBalls(await GetJson(ScoreboardState)));
    }

    [Fact]
    public async Task ANewRackLeavesTheClockIdleAtFullLengthWithoutRunningIt()
    {
        (await _client.GetAsync("/api/control/shotclock/start")).EnsureSuccessStatusCode();
        Assert.NotEqual(JsonValueKind.Null, (await GetJson(ScoreboardState)).GetProperty("shotClockEndsAt").ValueKind);

        (await _client.GetAsync("/api/control/rack/new")).EnsureSuccessStatusCode();

        // Not counting, but still on screen: the page draws the clock from these two fields together, so a rack that
        // left both empty would blank it rather than show the new rack's allowance.
        var rack = await GetJson(ScoreboardState);
        Assert.Equal(JsonValueKind.Null, rack.GetProperty("shotClockEndsAt").ValueKind);
        Assert.True(rack.GetProperty("shotClockArmed").GetBoolean());

        (await _client.GetAsync("/api/control/shotclock/start")).EnsureSuccessStatusCode();

        var started = await GetJson(ScoreboardState);
        Assert.False(started.GetProperty("shotClockArmed").GetBoolean());
        Assert.NotEqual(JsonValueKind.Null, started.GetProperty("shotClockEndsAt").ValueKind);
    }

    [Fact]
    public async Task ANewRackClearsTheBallTrackerButKeepsTheScore()
    {
        _gameManager.AddPoint(isPlayer1: true);
        (await _client.GetAsync("/api/control/balls/3/toggle")).EnsureSuccessStatusCode();
        (await _client.GetAsync("/api/control/balls/7/toggle")).EnsureSuccessStatusCode();

        (await _client.GetAsync("/api/control/rack/new")).EnsureSuccessStatusCode();

        var state = await GetJson(ScoreboardState);
        Assert.Empty(PocketedBalls(state));
        Assert.Equal(1, PlayerScore(state, isHome: true)); // a new rack is not a new match
    }

    [Fact]
    public async Task ResetMatchClearsTheScoreboardThePageShows()
    {
        _gameManager.InitializeGame(GameType.EightBall, RaceToMode.Single);
        _gameManager.AddPoint(isPlayer1: true);
        _gameManager.AddPoint(isPlayer1: false);
        _gameManager.AssignBallGroup(isHome: true, BallGroup.Solids);
        _gameManager.PocketBall(9);

        (await _client.GetAsync("/api/control/match/reset")).EnsureSuccessStatusCode();

        var state = await GetJson(ScoreboardState);

        Assert.Equal(0, PlayerScore(state, isHome: true));
        Assert.Equal(0, PlayerScore(state, isHome: false));
        Assert.Equal("Unassigned", PlayerGroup(state, isHome: true));
        Assert.Equal("Unassigned", PlayerGroup(state, isHome: false));
        Assert.Empty(PocketedBalls(state));
        Assert.False(state.GetProperty("isGameActive").GetBoolean());
        Assert.Equal(JsonValueKind.Null, state.GetProperty("winnerName").ValueKind);

        // A reset ends the match, it does not restyle the show: the overlay keeps previewing what was chosen.
        Assert.Equal("EightBall", state.GetProperty("gameType").GetString());
    }

    [Fact]
    public async Task APlayerIconIsServedAsItsOwnBytes()
    {
        byte[] bytes = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x01, 0x02, 0x03 };
        _gameManager.SetPlayerDetails(
            isHome: true,
            name: "Home",
            teamName: string.Empty,
            raceToTarget: 5,
            endCapIcon: EndCapIconData.ToDataUri("image/png", bytes));

        var playerId = _gameManager.GetStateSnapshot().Player1.Id;
        var response = await _client.GetAsync($"/overlay/api/players/{playerId}/icon");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/png", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(bytes, await response.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task AnUnknownPlayerHasNoIcon()
    {
        var response = await _client.GetAsync("/overlay/api/players/nobody/icon");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private async Task<JsonElement> GetJson(string path)
    {
        var response = await _client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    private static int HomeScore(JsonElement payload) => PlayerScore(payload, isHome: true);

    private static int PlayerScore(JsonElement state, bool isHome) =>
        state.GetProperty(isHome ? "home" : "away").GetProperty("score").GetInt32();

    private static string PlayerGroup(JsonElement state, bool isHome) =>
        state.GetProperty(isHome ? "home" : "away").GetProperty("ballGroup").GetString()!;

    private static int[] PocketedBalls(JsonElement state) =>
        state.GetProperty("pocketedBalls").EnumerateArray().Select(ball => ball.GetInt32()).ToArray();

    private static async Task<string> ReadFirstFrame(HttpResponseMessage response, CancellationToken ct)
    {
        await using var body = await response.Content.ReadAsStreamAsync(ct);
        return await new EventFrames(body).ReadFrameAsync(ct);
    }

    /// <summary>The JSON an SSE frame carries, which is what the page's <c>JSON.parse(event.data)</c> sees.</summary>
    private static JsonElement FramePayload(string frame)
    {
        Assert.StartsWith("data: ", frame);

        using var document = JsonDocument.Parse(frame["data: ".Length..]);
        return document.RootElement.Clone();
    }

    /// <summary>
    /// Reads SSE frames off a live response body, one at a time. It keeps whatever arrived past the frame it returned,
    /// because a single read can span two frames and dropping the tail would lose the next event — the thing the
    /// push-on-change test is looking for. Bytes, not text, so a character is never decoded across a read boundary.
    /// </summary>
    private sealed class EventFrames
    {
        private readonly Stream _body;
        private readonly byte[] _chunk = new byte[1024];
        private MemoryStream _pending = new();

        internal EventFrames(Stream body) => _body = body;

        internal async Task<string> ReadFrameAsync(CancellationToken ct)
        {
            while (true)
            {
                var buffered = _pending.ToArray();
                var end = IndexOfBlankLine(buffered);
                if (end >= 0)
                {
                    var frame = Encoding.UTF8.GetString(buffered, 0, end);

                    _pending = new MemoryStream();
                    _pending.Write(buffered, end + 2, buffered.Length - end - 2);
                    return frame;
                }

                var read = await _body.ReadAsync(_chunk, ct);
                Assert.True(read > 0, "the stream ended before it sent the frame under test");

                _pending.Write(_chunk, 0, read);
            }
        }

        private static int IndexOfBlankLine(byte[] bytes)
        {
            for (var i = 0; i + 1 < bytes.Length; i++)
            {
                if (bytes[i] == '\n' && bytes[i + 1] == '\n')
                    return i;
            }

            return -1;
        }
    }

    /// <summary>The <c>state.…</c> paths a page reads, from the asset this assembly embeds and serves.</summary>
    private static string[] PathsReadBy(string asset) =>
        StatePath.Matches(AssetText(asset))
            .Select(match => match.Groups[1].Value)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

    /// <summary>An asset's own text, from the bytes this assembly embeds and serves.</summary>
    private static string AssetText(string asset)
    {
        var assembly = typeof(OverlayHost).Assembly;
        var resource = assembly.GetManifestResourceNames()
            .Single(name => name.EndsWith(asset, StringComparison.OrdinalIgnoreCase));

        using var stream = assembly.GetManifestResourceStream(resource)!;
        using var reader = new StreamReader(stream);

        return reader.ReadToEnd();
    }

    private static bool TryResolve(JsonElement element, string path)
    {
        foreach (var segment in path.Split('.'))
        {
            if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(segment, out var next))
                return false;

            element = next;
        }

        return true;
    }
}
