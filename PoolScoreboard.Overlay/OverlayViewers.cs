namespace PoolScoreboard.Overlay;

/// <summary>The overlay pages, which is what decides who is watching what.</summary>
public enum OverlayPage
{
    /// <summary>The score bar an OBS browser source loads from <c>/overlay/scoreboard</c>.</summary>
    Scoreboard,

    /// <summary>The cue-ball dot's page, <c>/overlay/cueball</c>.</summary>
    CueBall
}

/// <summary>
/// The overlay pages connected to their event stream right now, per page.
/// <para>
/// A serving host and a browser source that never loaded look identical from the Controller until a point fails to
/// appear on stream: the server answers, the state endpoint is fine, and nothing says that no page is listening. The
/// only honest evidence is the stream connection itself — the page opens it on load and it closes when OBS shuts the
/// source down, reloads it or the page goes away — so each stream counts itself here for as long as it is open.
/// </para>
/// <para>
/// What it says is "a page is connected", not "OBS is showing it": a browser source that OBS keeps loaded while the
/// scene is not visible holds its stream open, and a page that is connected but not on screen is not a fault. The
/// count is deliberately per page, because a missing cue-ball dot and a missing score bar are different things to fix.
/// </para>
/// <para>
/// Every count is changed on a Kestrel thread — <see cref="Changed"/> arrives there, not on a UI thread — so a window
/// that binds these numbers hops to its own thread first, the way it does for a host that stops serving.
/// </para>
/// </summary>
public sealed class OverlayViewers
{
    private int _scoreboard;
    private int _cueBall;

    /// <summary>Raised after a page connects or goes away. May arrive on any thread.</summary>
    public event EventHandler? Changed;

    /// <summary>How many scoreboard pages are connected; 1 is what one OBS browser source gives.</summary>
    public int Scoreboard => Volatile.Read(ref _scoreboard);

    public int CueBall => Volatile.Read(ref _cueBall);

    /// <summary>
    /// Counts one connection to <paramref name="page"/> until the returned scope is disposed. The stream endpoint holds
    /// the scope for the length of the request, so the count falls when the client goes away rather than when the host
    /// notices.
    /// </summary>
    public IDisposable Enter(OverlayPage page)
    {
        if (page == OverlayPage.Scoreboard)
            Interlocked.Increment(ref _scoreboard);
        else
            Interlocked.Increment(ref _cueBall);

        Changed?.Invoke(this, EventArgs.Empty);
        return new Connection(this, page);
    }

    private void Leave(OverlayPage page)
    {
        if (page == OverlayPage.Scoreboard)
            Interlocked.Decrement(ref _scoreboard);
        else
            Interlocked.Decrement(ref _cueBall);

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>One page's stay: leaving twice would take another page's count with it, so it leaves once.</summary>
    private sealed class Connection : IDisposable
    {
        private OverlayViewers? _viewers;
        private readonly OverlayPage _page;

        internal Connection(OverlayViewers viewers, OverlayPage page)
        {
            _viewers = viewers;
            _page = page;
        }

        public void Dispose()
        {
            var viewers = Interlocked.Exchange(ref _viewers, null);
            viewers?.Leave(_page);
        }
    }
}
