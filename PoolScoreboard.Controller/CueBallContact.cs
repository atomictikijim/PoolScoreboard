namespace PoolScoreboard.Controller;

/// <summary>
/// Turns a click on the live view's cue-ball pad into the contact point the cue-ball overlay draws. The rule is
/// cueball.js's: the ball fills a square, a click inside it maps straight to a fraction of the ball, and a click
/// outside its circle is pulled onto the rim in that direction so the dot never lands off the sphere.
/// </summary>
public static class CueBallContact
{
    /// <summary>
    /// The contact point for a click at <paramref name="x" />, <paramref name="y" /> in a square pad
    /// <paramref name="size" /> across, as fractions of the ball's width and height (0..1). A pad with no measured
    /// size yields the centre rather than a coordinate that cannot be drawn.
    /// </summary>
    public static (double X, double Y) FromClick(double x, double y, double size)
    {
        if (size <= 0)
            return (0.5, 0.5);

        var radius = size / 2;
        var dx = x - radius;
        var dy = y - radius;
        var distance = Math.Sqrt(dx * dx + dy * dy);

        // Clamp the click to inside the ball's circle so the dot never lands off the sphere.
        var scale = distance > radius ? radius / distance : 1;

        return ((radius + dx * scale) / size, (radius + dy * scale) / size);
    }
}
