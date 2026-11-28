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

    /// <summary>
    /// Which way the side fills shade, in degrees from 0 to 360; 180 is the top-lit look the bar has always had. The
    /// same direction on both halves, so the light falls across the bar as one object rather than each side being lit
    /// on its own.
    /// </summary>
    public int GradientAngleDegrees { get; set; } = 180;

    /// <summary>
    /// How pronounced that ramp is, 0 to 100: 0 leaves a flat fill, and 50 is the original three-stop look — 18% lighter
    /// at the light end and 22% darker at the dark one, taken from each side's own background colour.
    /// </summary>
    public int GradientDepthPercent { get; set; } = 50;

    public int OverallScale { get; set; } = 100;
    public bool GlossyFinish { get; set; } = true;
    public EndCapStyle EndCapStyle { get; set; } = EndCapStyle.Dot;
    public ShooterIndicatorStyle ShooterIndicatorStyle { get; set; } = ShooterIndicatorStyle.Glow;

    public ScoreboardStyle Copy() => new()
    {
        CornerRoundness = CornerRoundness,
        SkewAngleDegrees = SkewAngleDegrees,
        GradientAngleDegrees = GradientAngleDegrees,
        GradientDepthPercent = GradientDepthPercent,
        OverallScale = OverallScale,
        GlossyFinish = GlossyFinish,
        EndCapStyle = EndCapStyle,
        ShooterIndicatorStyle = ShooterIndicatorStyle
    };
}
