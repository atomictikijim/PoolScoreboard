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
    /// Each half's light, as a colour rather than only a direction and a depth. The light direction and depth stay single,
    /// because one light falls across the bar, but its colour is per half: what a side's fill is lifted by at its lit end,
    /// and what that side's stretch of the 1px rim is drawn in. White is the neutral lift the fills had before the light
    /// could be coloured, so the default draws what the bar always drew.
    /// </summary>
    public string HomeLight { get; set; } = "#ffffff";

    public string AwayLight { get; set; } = "#ffffff";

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
        HomeLight = HomeLight,
        AwayLight = AwayLight
    };
}
