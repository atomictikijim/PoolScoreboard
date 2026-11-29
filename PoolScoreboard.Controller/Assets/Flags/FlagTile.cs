using System.ComponentModel;

namespace PoolScoreboard.Controller.Assets.Flags;

/// <summary>
/// One tile of the flag picker: the entry it stands for, and the artwork, which is loaded only when the tile comes near
/// the visible part of the list.
/// </summary>
/// <remarks>
/// Each flag is an SVG that SharpVectors parses when its source is set — 13 to 40 ms each, measured — and the picker
/// builds all 305 tiles to show two rows of them, so setting every source at once made the window take twenty-odd
/// seconds to appear. A tile keeps its flag once it has one, so scrolling only ever pays for what it has not seen.
/// </remarks>
public sealed class FlagTile : INotifyPropertyChanged
{
    private static readonly PropertyChangedEventArgs IconChanged = new(nameof(Icon));

    private Uri? _icon;

    public FlagTile(FlagIconEntry entry) => Entry = entry;

    public FlagIconEntry Entry { get; }

    public string Label => Entry.Label;

    /// <summary>The flag, or null while the tile is out of view.</summary>
    public Uri? Icon
    {
        get => _icon;
        set
        {
            if (_icon == value)
                return;

            _icon = value;
            PropertyChanged?.Invoke(this, IconChanged);
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}
