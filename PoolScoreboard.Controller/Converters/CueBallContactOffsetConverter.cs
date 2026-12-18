using System.Globalization;
using System.Windows.Data;

namespace PoolScoreboard.Controller.Converters;

/// <summary>
/// Places the live view's cue-ball contact dot: a 0..1 contact fraction along one axis becomes the dot's pixel
/// offset on the pad. The converter parameter is the pad's size and the dot's size as "64,14", so the dot's centre
/// sits on the fraction — the same point the OBS page draws — rather than its corner, and a click in the middle of
/// the ball puts the dot in the middle. A malformed parameter yields 0 rather than throwing inside a binding.
/// </summary>
public class CueBallContactOffsetConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not double fraction || parameter is not string sizes)
            return 0d;

        var parts = sizes.Split(',');
        if (parts.Length != 2
            || !double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var padSize)
            || !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var dotSize))
            return 0d;

        return Math.Clamp(fraction, 0d, 1d) * padSize - dotSize / 2;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
