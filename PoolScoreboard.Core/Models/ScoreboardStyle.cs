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
    /// How far the bar's interior bands lean, in degrees from -12 to 12; 0 is upright. A lean and rounded capsule
    /// ends are two different shapes, so the ends are square whenever this is non-zero — and that rule is
    /// <see cref="GameManager.SetScoreboardStyle"/>'s, so a preset, a saved profile and a Stream Deck write all
    /// land on the same look rather than each choosing whether the radius still applies.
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
