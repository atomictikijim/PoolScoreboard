namespace PoolScoreboard.Core.Persistence;

/// <summary>
/// One file holding what this app keeps on one machine — the operator's look, the saved players with their artwork,
/// and the recorded matches — so a rebuild or a second PC starts with the season rather than without it.
/// <para>
/// Pure, like the rest of this folder: what a backup holds, how much of it fits and how an import reads it are all
/// here so they are unit-tested. The Controller owns the file and the two dialogs; the icons travel as data URIs
/// rather than as the files they are saved as, because a backup is one file the operator can move.
/// </para>
/// <para>
/// An import adds rather than replaces: the look is one choice so it is put back as it was, but the saved players and
/// the recorded matches are only added where this machine does not already hold them — see
/// <see cref="PlayerRoster.Merge"/> and <see cref="MatchArchive.Merge"/>.
/// </para>
/// </summary>
public class BackupBundle
{
    /// <summary>Bumped whenever the shape below changes, so an older build does not import a newer backup.</summary>
    public const int Version = 1;

    public int FileVersion { get; set; } = Version;

    /// <summary>When the file was written, from the caller's clock — Core has no clock of its own.</summary>
    public DateTimeOffset WrittenAt { get; set; }

    /// <summary>The look, or null for a backup that holds only players or matches.</summary>
    public OperatorProfile? Profile { get; set; }

    /// <summary>Each side's end-cap artwork, as the data URI the settings store turns into an icon file.</summary>
    public string? HomeIcon { get; set; }

    public string? AwayIcon { get; set; }

    public List<BackupPlayer> Players { get; set; } = new();

    /// <summary>The recorded matches, newest first, the order the archive itself keeps.</summary>
    public List<MatchRecord> Matches { get; set; } = new();

    /// <summary>Whether this file is one this build can read — the one rule an import checks before it writes anything.</summary>
    public bool IsFromThisVersion => FileVersion == Version;

    /// <summary>
    /// Whether there is anything to put back. A file with no look, no players and no matches is not an error to
    /// parse, it is simply empty — and saying so beats reporting a successful import that changed nothing.
    /// </summary>
    public bool HasAnything => Profile is not null || Players.Count > 0 || Matches.Count > 0;

    /// <summary>
    /// Builds a backup from what the app holds now: the profile it is about to save, both sides' artwork as data URIs,
    /// every saved player with the artwork behind its id, and the whole archive. Each list is cut to the cap its own
    /// file uses, so a backup is never bigger than the files it came from.
    /// </summary>
    public static BackupBundle Capture(
        OperatorProfile? profile,
        string? homeIcon,
        string? awayIcon,
        IEnumerable<RosterEntry>? players,
        Func<string, string?>? iconOf,
        MatchArchive? archive,
        DateTimeOffset writtenAt)
    {
        var bundle = new BackupBundle
        {
            Profile = profile,
            HomeIcon = homeIcon,
            AwayIcon = awayIcon,
            WrittenAt = writtenAt
        };

        foreach (var player in (players ?? Enumerable.Empty<RosterEntry>()).Take(PlayerRoster.MaxEntries))
        {
            bundle.Players.Add(new BackupPlayer
            {
                Id = player.Id,
                Name = player.Name,
                TeamName = player.TeamName,
                RaceToTarget = player.RaceToTarget,
                Icon = iconOf?.Invoke(player.Id)
            });
        }

        foreach (var match in (archive?.Matches ?? new List<MatchRecord>()).Take(MatchArchive.MaxRecords))
            bundle.Matches.Add(match);

        return bundle;
    }

    /// <summary>
    /// The players this file holds, as a roster: blank names and blank ids are dropped because neither can name a
    /// saved player, and the list is cut to the roster's own cap.
    /// </summary>
    public PlayerRoster ReadRoster()
    {
        var roster = new PlayerRoster();

        foreach (var player in (Players ?? new List<BackupPlayer>()).Take(PlayerRoster.MaxEntries))
        {
            if (string.IsNullOrWhiteSpace(player.Id) || string.IsNullOrWhiteSpace(player.Name))
                continue;

            roster.Players.Add(new RosterEntry
            {
                Id = player.Id,
                Name = player.Name.Trim(),
                TeamName = (player.TeamName ?? string.Empty).Trim(),
                RaceToTarget = player.RaceToTarget
            });
        }

        return roster;
    }

    /// <summary>The matches this file holds, in this build's archive shape and under its cap.</summary>
    public MatchArchive ReadArchive()
    {
        var archive = new MatchArchive();

        foreach (var match in (Matches ?? new List<MatchRecord>()).Take(MatchArchive.MaxRecords))
        {
            if (match is not null)
                archive.Matches.Add(match);
        }

        return archive;
    }

    /// <summary>
    /// What the file holds, for a status line — "the look, 6 saved players and 24 matches". Written here rather than
    /// in the window so the sentence and the counts it names come from the same three lists.
    /// </summary>
    public string Summary()
    {
        var parts = new List<string>();

        if (Profile is not null)
            parts.Add("the look");

        if (Players.Count > 0)
            parts.Add(Count(Players.Count, "saved player", "saved players"));

        if (Matches.Count > 0)
            parts.Add(Count(Matches.Count, "match", "matches"));

        return parts.Count == 0 ? "nothing" : Listing(parts);
    }

    private static string Count(int count, string one, string many) => $"{count} {(count == 1 ? one : many)}";

    private static string Listing(IReadOnlyList<string> parts) => parts.Count switch
    {
        1 => parts[0],
        2 => $"{parts[0]} and {parts[1]}",
        _ => $"{string.Join(", ", parts.Take(parts.Count - 1))} and {parts[^1]}"
    };
}

/// <summary>One saved player as a backup carries them, with the artwork behind their id inline.</summary>
public class BackupPlayer
{
    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string TeamName { get; set; } = string.Empty;

    public int RaceToTarget { get; set; } = 5;

    /// <summary>The end-cap artwork as a data URI, or null when this player has none.</summary>
    public string? Icon { get; set; }
}
