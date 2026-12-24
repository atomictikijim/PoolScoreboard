using PoolScoreboard.Core.Enums;
using PoolScoreboard.Core.Models;

namespace PoolScoreboard.Core.Persistence;

/// <summary>
/// The part of a match in progress worth surviving a crash: the scores and everything the overlay would get
/// wrong if it came back blank — game type, Race-To mode, ball groups, pocketed balls, whose turn it is and the
/// shot clock (a running deadline, a paused time or a rack waiting at its full length, plus who has spent their
/// extension this rack). Kept in Core with no file access, so capture and restore are unit-testable; the
/// Controller owns reading and writing it.
/// <para>
/// The players' names, Race-To targets and artwork are not here: they belong to the operator profile, which
/// is restored before this and is what the scores are judged against.
/// </para>
/// </summary>
public class ResumableMatch
{
    /// <summary>Bumped whenever the shape below changes, so an older build does not resume a newer file.</summary>
    public const int Version = 1;

    public int FileVersion { get; set; } = Version;

    /// <summary>
    /// The match this snapshot belongs to, so a match restored after a crash keeps the identity the history
    /// records it under — otherwise relaunching a finished match would file it a second time.
    /// </summary>
    public string MatchId { get; set; } = string.Empty;

    /// <summary>
    /// When the match started, so a match resumed after a crash still has a length in the history. Null in a file
    /// written before this existed, which reads as a match whose length is not known — deliberately not a version
    /// bump: the field is additive, an older build on this file resumes it and only drops the start, and a bumped
    /// file would refuse to resume a match in progress for the sake of a number.
    /// </summary>
    public DateTimeOffset? StartedAt { get; set; }

    public GameType GameType { get; set; }

    public RaceToMode RaceToMode { get; set; }

    public int HomeScore { get; set; }

    public int AwayScore { get; set; }

    public bool HomeIsCurrentShooter { get; set; }

    public BallGroup HomeBallGroup { get; set; }

    public BallGroup AwayBallGroup { get; set; }

    public List<int> PocketedBalls { get; set; } = new();

    /// <summary>
    /// The deadline of a clock that was counting when the snapshot was taken, or null. Kept as the instant rather
    /// than as a number of seconds left, so a relaunch reads the clock for what it really is: a shot started at
    /// 20:00 ends at 20:00:40 even if the app was closed for a minute, and one that ran out while it was closed
    /// comes back at 0:00 rather than with time it never had.
    /// </summary>
    public DateTimeOffset? ShotClockEndsAt { get; set; }

    /// <summary>True while the clock was showing at the full length after a new rack, waiting for a start.</summary>
    public bool ShotClockArmed { get; set; }

    /// <summary>The time a paused clock was holding when the snapshot was taken, or null when none was paused.</summary>
    public TimeSpan? ShotClockPausedRemaining { get; set; }

    /// <summary>Whether each side had spent their one extension this rack, so a resumed rack does not hand it back.</summary>
    public bool HomeShotClockExtensionUsed { get; set; }

    public bool AwayShotClockExtensionUsed { get; set; }

    /// <summary>
    /// Reads a snapshot, returning null when there is no match to resume. A state at setup is deliberately
    /// not saved, which is what lets the caller treat "nothing to resume" as "delete the file".
    /// </summary>
    public static ResumableMatch? Capture(GameState state)
    {
        if (!state.IsGameActive)
            return null;

        return new ResumableMatch
        {
            MatchId = state.MatchId,
            StartedAt = state.MatchStartedAt,
            GameType = state.GameType,
            RaceToMode = state.RaceToMode,
            HomeScore = state.Player1Score,
            AwayScore = state.Player2Score,
            HomeIsCurrentShooter = ReferenceEquals(state.CurrentShooter, state.Player1),
            HomeBallGroup = state.Player1.BallGroup,
            AwayBallGroup = state.Player2.BallGroup,
            PocketedBalls = state.PocketedBalls.OrderBy(number => number).ToList(),
            ShotClockEndsAt = state.ShotClockEndsAt,
            ShotClockArmed = state.ShotClockArmed,
            ShotClockPausedRemaining = state.ShotClockPausedRemaining,
            HomeShotClockExtensionUsed = state.HomeShotClockExtensionUsed,
            AwayShotClockExtensionUsed = state.AwayShotClockExtensionUsed
        };
    }
}
