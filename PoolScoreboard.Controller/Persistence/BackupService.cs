using System.IO;
using PoolScoreboard.Core.Persistence;

namespace PoolScoreboard.Controller.Persistence;

/// <summary>The look an export writes: what is on screen now, with each side's artwork as a data URI.</summary>
internal sealed record BackupLook(OperatorProfile Profile, string? HomeIcon, string? AwayIcon);

/// <summary>What an import put back, so the screen that called it can show it without a relaunch.</summary>
internal sealed record BackupRestore(
    OperatorProfile? Profile,
    string? HomeIcon,
    string? AwayIcon,
    int PlayersAdded,
    int MatchesAdded);

/// <summary>
/// An export and an import, over the three stores that own <c>settings.json</c>, <c>roster.json</c> and
/// <c>history.json</c>. Kept out of the window so both directions can be driven against a throwaway folder: the window
/// supplies the look and the two paths, and everything that decides what a backup holds and what an import keeps is
/// here.
/// <para>
/// An import writes the files and reports what it wrote; applying the restored look to the running app is the
/// caller's job — the import cannot reach the game state, and the same import on a folder with no app open needs
/// nothing applied.
/// </para>
/// </summary>
internal sealed class BackupService
{
    private readonly OperatorSettingsStore _settings;
    private readonly PlayerRosterStore _roster;
    private readonly MatchHistoryStore _history;
    private readonly BackupStore _backups = new();

    public BackupService(string? rootFolder = null)
    {
        RootFolder = rootFolder ?? AppDataFolder.Root;
        _settings = new OperatorSettingsStore(RootFolder);
        _roster = new PlayerRosterStore(RootFolder);
        _history = new MatchHistoryStore(RootFolder);
    }

    /// <summary>The folder this service backs up, so a caller can say which install a file came from.</summary>
    public string RootFolder { get; }

    /// <summary>
    /// Writes one file holding the look it is handed — the live one, not the last debounced save, whose write may
    /// still be pending — the saved players with their artwork, and the whole archive.
    /// </summary>
    public bool TryExport(BackupLook look, string path, out string status)
    {
        var roster = _roster.Load();
        var bundle = BackupBundle.Capture(
            look.Profile,
            look.HomeIcon,
            look.AwayIcon,
            roster.Players,
            _roster.LoadIcon,
            _history.Load(),
            DateTimeOffset.Now);

        if (!_backups.TryWrite(path, bundle, out status))
            return false;

        status = $"Exported {bundle.Summary()} to {Path.GetFileName(path)}.";
        return true;
    }

    /// <summary>
    /// Puts a backup back: the look is replaced, the saved players and the matches are added where this folder does
    /// not already hold them. Returns what it restored, or null when nothing was written — the file was refused, or
    /// the look itself could not be saved, in which case the rest is not attempted on top of a half restore.
    /// </summary>
    public BackupRestore? TryImport(string path, out string status)
    {
        var read = _backups.Read(path);
        if (read.Status != BackupReadStatus.Ok || read.Bundle is null)
        {
            status = read.Detail;
            return null;
        }

        var bundle = read.Bundle;

        // The look first and on its own: it is one choice, so it is replaced rather than merged, and a folder that
        // will not take it is a folder that would also fail the two lists.
        if (bundle.Profile is not null && !_settings.TrySave(bundle.Profile, bundle.HomeIcon, bundle.AwayIcon))
        {
            status = "The look in that backup could not be written, so nothing was imported.";
            return null;
        }

        var roster = _roster.Load();
        var arriving = bundle.ReadRoster();
        var playersAdded = roster.Merge(arriving.Players);

        // Only the players the roster took keep their artwork: one already here is that player, and its current icon
        // is the one already on this machine. Read from the file's own list, which is where the data URIs are.
        foreach (var player in (bundle.Players ?? new List<BackupPlayer>())
                     .Where(player => roster.Players.Any(held => held.Id == player.Id)))
        {
            _roster.SetIcon(player.Id, player.Icon);
        }

        var rosterSaved = _roster.TrySave(roster);

        var archive = _history.Load();
        var matchesAdded = archive.Merge(bundle.Matches);
        var historySaved = matchesAdded == 0 || _history.TrySave(archive);

        status = Describe(bundle, playersAdded, matchesAdded, rosterSaved, historySaved);

        return new BackupRestore(bundle.Profile, bundle.HomeIcon, bundle.AwayIcon, playersAdded, matchesAdded);
    }

    private static string Describe(BackupBundle bundle, int playersAdded, int matchesAdded, bool rosterSaved, bool historySaved)
    {
        var parts = new List<string>();

        if (bundle.Profile is not null)
            parts.Add("the look");

        if (playersAdded > 0)
            parts.Add($"{playersAdded} new saved player{(playersAdded == 1 ? string.Empty : "s")}");

        if (matchesAdded > 0)
            parts.Add($"{matchesAdded} new match{(matchesAdded == 1 ? string.Empty : "es")}");

        var text = parts.Count == 0
            ? "Imported nothing new: this machine already holds everything in that backup."
            : $"Imported {Listing(parts)}.";

        if (!rosterSaved)
            text += " The saved players could not be written, so they are only on screen.";

        if (!historySaved)
            text += " The recorded matches could not be written, so the file still holds the matches it had.";

        return text;
    }

    private static string Listing(IReadOnlyList<string> parts) => parts.Count switch
    {
        1 => parts[0],
        2 => $"{parts[0]} and {parts[1]}",
        _ => $"{string.Join(", ", parts.Take(parts.Count - 1))} and {parts[^1]}"
    };
}
