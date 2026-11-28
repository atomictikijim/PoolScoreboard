namespace PoolScoreboard.Core.Models;

/// <summary>
/// Operator-set overlay colors. Values are hex color strings (e.g. "#1a2332").
/// </summary>
public class ColorTheme
{
    public string HomeBackground { get; set; } = "#1a2332";
    public string AwayBackground { get; set; } = "#1a2332";
    public string HomeAccent { get; set; } = "#00d4ff";
    public string AwayAccent { get; set; } = "#00d4ff";
    public string HomeText { get; set; } = "#f0f0f0";
    public string AwayText { get; set; } = "#f0f0f0";

    /// <summary>
    /// The centre band — the Race-To segment between the two halves, which is the bar showing between their fills —
    /// and its label. A pair of their own rather than a share of one side's, because the band belongs to neither half;
    /// the defaults are the bar's own black and white, which is how it was drawn before the operator could set them.
    /// </summary>
    public string CenterBackground { get; set; } = "#000000";

    public string CenterText { get; set; } = "#ffffff";

    /// <summary>
    /// The light the bar is lit by, as a colour rather than only a direction and a depth: the gradient's light end takes
    /// it, and so does the 1px rim on the edge that end faces, since that rim is this light rather than a second one. One
    /// colour for both halves because one light falls across the bar. White is the neutral lift the fills had before the
    /// light could be coloured, so the default draws what the bar always drew.
    /// </summary>
    public string LightColor { get; set; } = "#ffffff";

    public ColorTheme Copy() => new()
    {
        HomeBackground = HomeBackground,
        AwayBackground = AwayBackground,
        HomeAccent = HomeAccent,
        AwayAccent = AwayAccent,
        HomeText = HomeText,
        AwayText = AwayText,
        CenterBackground = CenterBackground,
        CenterText = CenterText,
        LightColor = LightColor
    };
}
