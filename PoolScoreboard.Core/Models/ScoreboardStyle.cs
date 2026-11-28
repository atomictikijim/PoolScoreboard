using PoolScoreboard.Core.Enums;

namespace PoolScoreboard.Core.Models;

/// <summary>
/// Operator-set visual styling for the overlay's score bar. Defaults reproduce the overlay's
/// original hardcoded look, so an unstyled/pre-match <see cref="GameState"/> renders unchanged.
/// </summary>
public class ScoreboardStyle
{
    public int CornerRoundness { get; set; } = 100;

    /// <summary>
    /// How far the bar's interior bands lean, in degrees from -12 to 12; 0 is upright. A lean squares the bar's own
    /// ends while it is set — the overlay page does that from this number — while <see cref="CornerRoundness"/> is
    /// kept either way: it still rounds the badges, the caps and the clock, and it is what those ends return to.
    /// </summary>
    public int SkewAngleDegrees { get; set; }

    public int OverallScale { get; set; } = 100;
    public bool GlossyFinish { get; set; } = true;
    public EndCapStyle EndCapStyle { get; set; } = EndCapStyle.Dot;
    public ShooterIndicatorStyle ShooterIndicatorStyle { get; set; } = ShooterIndicatorStyle.Glow;

    public ScoreboardStyle Copy() => new()
    {
        CornerRoundness = CornerRoundness,
        SkewAngleDegrees = SkewAngleDegrees,
        OverallScale = OverallScale,
        GlossyFinish = GlossyFinish,
        EndCapStyle = EndCapStyle,
        ShooterIndicatorStyle = ShooterIndicatorStyle
    };
}
