using System;
using PoolScoreboard.Controller.Diagnostics;
using PoolScoreboard.Controller.Persistence;
using PoolScoreboard.Controller.ViewModels;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// The intervals and ceilings CLAUDE quotes but nothing else reads: the overlay probe's cadence and patience, both
/// saves' debounces, the readout's tick and the point where the log is rotated.
/// <para>
/// Each was a number in the project notes with no fact behind it. The probe's are private and replaced with
/// milliseconds by the banner tests, the debounces drive timers no test waits on, and the log's cap is only ever
/// exercised through a cap a test passes in, so the default was never read. They are still numbers the notes make a
/// claim about — how long a dead overlay takes to show, how long after the last keystroke the profile is written — so
/// they are held where they live rather than dropped from the prose.
/// </para>
/// </summary>
public sealed class TimingDefaultTests
{
    [Fact]
    public void TheOverlayIsProbedEveryThreeSecondsAndWaitsTwoForAnAnswer()
    {
        Assert.Equal(TimeSpan.FromSeconds(3), OverlayHostSession.DefaultCheckInterval);
        Assert.Equal(TimeSpan.FromSeconds(2), OverlayHostSession.CheckTimeout);
    }

    [Fact]
    public void AMissedProbeIsConfirmedBeforeTheBanner() =>
        Assert.Equal(TimeSpan.FromMilliseconds(250), OverlayHostSession.ConfirmDelay);

    [Fact]
    public void TheProfileIsWrittenThreeQuartersOfASecondAfterTheLastChange() =>
        Assert.Equal(TimeSpan.FromMilliseconds(750), App.SaveDebounce);

    [Fact]
    public void TheMatchIsSavedHalfASecondAfterAChange() =>
        Assert.Equal(TimeSpan.FromMilliseconds(500), MatchAutosave.DefaultDelay);

    [Fact]
    public void TheShotClockReadoutIsRecomputedFourTimesASecond() =>
        Assert.Equal(TimeSpan.FromMilliseconds(250), GameViewModel.ReadoutRefresh);

    [Fact]
    public void TheLogRotatesAtAMegabyte() =>
        Assert.Equal(1L << 20, TraceLogFile.DefaultRotateBeyondBytes);

    [Fact]
    public void ARotatedLogIsKeptForAWeek() =>
        Assert.Equal(TimeSpan.FromDays(7), TraceLogFile.DefaultRetentionAge);
}
