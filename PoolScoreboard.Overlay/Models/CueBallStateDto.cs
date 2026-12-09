namespace PoolScoreboard.Overlay.Models;

/// <summary>
/// Wire-format snapshot of the cue-ball contact point sent to the <c>/overlay/cueball</c> page.
/// <para>
/// <c>StaleCueEnabled</c> is here because the page cannot mark a dead stream without being told the cue is wanted at
/// all: the scoreboard's payload has carried it since the cue was added, and the cue-ball page's payload carries none of
/// the look settings, so a frozen ball had nothing to say it was frozen.
/// </para>
/// </summary>
public class CueBallStateDto
{
    public double? X { get; init; }
    public double? Y { get; init; }
    public bool StaleCueEnabled { get; init; }
}
