using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using PoolScoreboard.Controller.Persistence;
using PoolScoreboard.Core.Persistence;

namespace PoolScoreboard.Controller;

/// <summary>
/// The recorded matches, newest first, with how many each name has won above them. Reading and deleting only: a
/// match is filed by the save button on the live view, so nothing here creates one — and the setup screen and live
/// view are untouched, which is why this is a window of its own rather than a third screen behind the same toggles.
/// <para>
/// It reads and writes through <see cref="MatchHistoryStore"/> rather than holding a copy of the archive, so
/// deleting a row shows the history as the file now holds it: the row goes, and the win chips are recounted from
/// what is left. The store is passed in, which is what lets a test point it at a throwaway folder.
/// </para>
/// </summary>
public partial class HistoryWindow : Window, INotifyPropertyChanged
{
    private readonly MatchHistoryStore _store;
    private readonly Func<HistoryMatch, bool> _confirmDelete;

    internal HistoryWindow(MatchHistoryStore store, Func<HistoryMatch, bool>? confirmDelete = null)
    {
        InitializeComponent();

        _store = store;
        _confirmDelete = confirmDelete ?? ConfirmWithDialog;

        DataContext = this;
        Reload();
    }

    /// <summary>Newest first, as the archive stores them.</summary>
    public ObservableCollection<HistoryMatch> Matches { get; } = new();

    /// <summary>Most wins first, as <see cref="MatchArchive.Standings"/> orders them.</summary>
    public ObservableCollection<MatchStanding> Standings { get; } = new();

    /// <summary>
    /// The archive as days of play, newest first — the session totals. The five most recent only: an archive can hold
    /// a season of days, and a wall of chips is not what anyone came to read. <see cref="Totals"/> underneath carries
    /// the whole of it.
    /// </summary>
    public ObservableCollection<HistorySession> Sessions { get; } = new();

    /// <summary>Time recorded across the whole archive, for the line under the session chips.</summary>
    public string Totals { get; private set; } = string.Empty;

    /// <summary>How many days of play the chip row shows before <see cref="Totals"/> speaks for the rest.</summary>
    private const int ShownSessions = 5;

    /// <summary>What the placeholder text binds to, so an empty history says so instead of looking broken.</summary>
    public bool HasNoMatches => Matches.Count == 0;

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>
    /// Removes one match once the operator confirms it. Internal rather than private so a test can delete through
    /// the same path the button takes, with a confirm callback that answers yes or no — a real dialog would block
    /// the test run.
    /// </summary>
    internal void DeleteMatch(HistoryMatch match)
    {
        if (!_confirmDelete(match))
            return;

        if (!_store.TryDelete(match.MatchId))
        {
            MessageBox.Show(
                this,
                "That match could not be removed from the history file. It is unchanged.",
                "Match history",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        Reload();
    }

    private void Reload()
    {
        var archive = _store.Load();

        Matches.Clear();
        foreach (var record in archive.Matches)
            Matches.Add(HistoryMatch.From(record));

        Standings.Clear();
        foreach (var standing in archive.Standings())
            Standings.Add(standing);

        Sessions.Clear();
        foreach (var session in archive.Sessions().Take(ShownSessions))
            Sessions.Add(HistorySession.From(session));

        Totals = HistoryTime.Total(archive);

        OnPropertyChanged(nameof(HasNoMatches));
        OnPropertyChanged(nameof(Totals));
    }

    private bool ConfirmWithDialog(HistoryMatch match) =>
        MessageBox.Show(
            this,
            $"Delete {match.Summary} from the history? This cannot be undone.",
            "Delete match",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question) == MessageBoxResult.Yes;

    private void DeleteMatch_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: HistoryMatch match })
            DeleteMatch(match);
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}

/// <summary>
/// How long a span reads on a chip or in a row: hours and minutes once there is an hour to show, minutes under
/// that, and "&lt;1 m" for a span too short to call a minute. Never a seconds figure — a match's length to the second
/// is noise in a list, and the tooltip carries the exact reading where someone wants it.
/// </summary>
internal static class HistoryTime
{
    public static string Format(TimeSpan span) => span.TotalMinutes switch
    {
        < 1 => "<1 m",
        < 60 => $"{(int)span.TotalMinutes} m",
        _ => $"{(int)span.TotalHours} h {span.Minutes} m"
    };

    /// <summary>
    /// The archive's total, and how many of its matches it is made of when some have no start. A total over four of
    /// six matches must not read as the whole history, so the ones it does not cover are named rather than dropped.
    /// </summary>
    public static string Total(MatchArchive archive)
    {
        if (archive.Matches.Count == 0)
            return string.Empty;

        var line = $"All recorded · {archive.Matches.Count} matches · {Format(archive.TotalDuration)} on the table";
        return archive.TimedMatches == archive.Matches.Count
            ? line
            : $"{line} (timed for {archive.TimedMatches} of them)";
    }
}

/// <summary>One day of play as a chip: when, how many matches, and how long they took.</summary>
public sealed class HistorySession
{
    private HistorySession(string day, string matches, string duration)
    {
        Day = day;
        Matches = matches;
        Duration = duration;
    }

    /// <summary>The day, as an operator reads a date rather than as it is stored.</summary>
    public string Day { get; }

    /// <summary>How many matches were recorded on it.</summary>
    public string Matches { get; }

    /// <summary>Their time on the table.</summary>
    public string Duration { get; }

    public static HistorySession From(MatchSession session) => new(
        session.Day.ToString("yyyy-MM-dd"),
        session.Matches == 1 ? "· 1 match · " : $"· {session.Matches} matches · ",
        HistoryTime.Format(session.Duration));
}

/// <summary>One row of the match list, formatted the way it reads on screen rather than the way it is stored.</summary>
public sealed class HistoryMatch
{
    private HistoryMatch(string matchId, string when, string home, string score, string away, string winner, string length, string lengthTip)
    {
        MatchId = matchId;
        When = when;
        Home = home;
        Score = score;
        Away = away;
        Winner = winner;
        Length = length;
        LengthTip = lengthTip;
        Summary = $"{home} {score} {away} ({when})";
    }

    /// <summary>Which record this row is, so the delete button can name it to the store.</summary>
    public string MatchId { get; }

    /// <summary>Local time: a record is stored with its offset, which is not what an operator reads off a list.</summary>
    public string When { get; }

    public string Home { get; }

    public string Score { get; }

    public string Away { get; }

    public string Winner { get; }

    /// <summary>
    /// How long the match took, or a dash when its start is not known — a record written before a start was saved, or
    /// one resumed from a file that had none. A dash says so; a made-up length would not.
    /// </summary>
    public string Length { get; }

    /// <summary>The same reading in full, for the cell's tip: a span to the second, or why there is none.</summary>
    public string LengthTip { get; }

    /// <summary>The row as one sentence, for the delete confirmation.</summary>
    public string Summary { get; }

    public static HistoryMatch From(MatchRecord record)
    {
        var home = Display(record.HomeName);
        var away = Display(record.AwayName);

        return new HistoryMatch(
            record.MatchId,
            record.CompletedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
            home,
            $"{record.HomeScore} – {record.AwayScore}",
            away,
            record.HomeWon ? home : away,
            record.Duration is { } duration ? HistoryTime.Format(duration) : "—",
            record.Duration is { } exact
                ? $"{HistoryTime.Format(exact)} — {(int)exact.TotalHours}:{exact.Minutes:00}:{exact.Seconds:00} on the table"
                : "This match's start was not recorded, so its length is not known.");
    }

    /// <summary>A side the operator never named still occupies a row, so it gets a dash rather than a blank cell.</summary>
    private static string Display(string? name) =>
        string.IsNullOrWhiteSpace(name) ? "—" : name.Trim();
}
