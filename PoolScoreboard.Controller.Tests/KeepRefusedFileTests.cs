using System.IO;
using System.Text.Json;
using PoolScoreboard.Controller.Persistence;
using PoolScoreboard.Core;
using PoolScoreboard.Core.Enums;
using PoolScoreboard.Core.Models;
using PoolScoreboard.Core.Persistence;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// One rule, five stores. <c>history.json</c>, <c>match.json</c>, <c>presets.json</c>, <c>settings.json</c> and
/// <c>roster.json</c> each refuse a file another version wrote and keep it before the next save replaces it — and each
/// carries its own copy of that machinery, with its own flag, its own two names and its own place the keep runs, so one
/// of them can drift while every store's own tests stay green.
/// <para>
/// These facts drive all five through the same scenario: the file is refused, the save that follows keeps it, a second
/// save leaves the kept copy alone, and a file that cannot be kept is not written over. They are one test on purpose —
/// the promise is one promise — and it reports every drifting store together rather than stopping at the first, which
/// is what keeps a fix from being one store deep.
/// </para>
/// <para>
/// What is particular to a store stays in that store's own tests: the artwork a kept <c>settings.json</c> names, the
/// name each later copy is given, and the read that ends a refusal.
/// </para>
/// </summary>
public sealed class KeepRefusedFileTests
{
    /// <summary>The version every store in this build writes and reads.</summary>
    private const int ThisVersion = 1;

    /// <summary>The version in the files the scenario seeds, as a newer build would write it.</summary>
    private const int KeptVersion = 2;

    private static readonly DateTimeOffset CompletedAt = new(2026, 12, 9, 21, 30, 0, TimeSpan.FromHours(1));

    [Fact]
    public void EveryStoreKeepsTheFileItRefuses()
    {
        var failures = new List<string>();

        foreach (var store in AllStores)
        {
            Check(store, "the refused file is kept before the save", KeptBeforeTheSave, failures);
            Check(store, "the kept file is left alone by the next save", LeftAloneByTheNextSave, failures);
            Check(store, "nothing is written when the file cannot be kept", NothingWrittenWhenItCannotBeKept, failures);
        }

        Assert.True(
            failures.Count == 0,
            "A store has drifted from the keep-before-saving rule:" +
            Environment.NewLine + "  " + string.Join(Environment.NewLine + "  ", failures));
    }

    private static void Check(StoreCase store, string what, Func<StoreCase, string?> scenario, List<string> failures)
    {
        string? failure;

        try
        {
            failure = scenario(store);
        }
        catch (Exception exception)
        {
            // A keep that did not happen usually shows as a missing file, which throws where the check reads it: that
            // is this store's drift, and the other four still have to be reported in the same run.
            failure = exception.GetType().Name + ": " + exception.Message;
        }

        if (failure is not null)
            failures.Add($"{store.Name} — {what}: {failure}");
    }

    /// <summary>The file from a newer build is refused, and the save that follows keeps it before writing its own.</summary>
    private static string? KeptBeforeTheSave(StoreCase store) => InAFolder(store, kept =>
    {
        kept.WriteFileFromAnotherVersion();
        kept.Load();

        if (!kept.Save())
            return "the save reported failure";

        var keptVersion = kept.VersionOf(kept.NewerPath);
        var writtenVersion = kept.VersionOf(kept.MainPath);

        return keptVersion == KeptVersion && writtenVersion == ThisVersion
            ? null
            : $"the kept copy is version {keptVersion} and the file this build wrote is version {writtenVersion}";
    });

    /// <summary>
    /// A save here does not read first, so the keep has to end the refusal itself: without that, the second save moves
    /// this build's own file onto the preserved copy as though it were the refused one.
    /// </summary>
    private static string? LeftAloneByTheNextSave(StoreCase store) => InAFolder(store, kept =>
    {
        kept.WriteFileFromAnotherVersion();
        kept.Load();

        if (!kept.Save())
            return "the first save reported failure";

        if (!kept.Save())
            return "the second save reported failure";

        var keptVersion = kept.VersionOf(kept.NewerPath);

        return keptVersion == KeptVersion
            ? null
            : $"the kept copy is version {keptVersion} after a second save";
    });

    /// <summary>
    /// A folder where the preserved copy would go makes the keep fail while the save itself could still write — a file
    /// held open would fail both, and would pass this without the guard.
    /// </summary>
    private static string? NothingWrittenWhenItCannotBeKept(StoreCase store) => InAFolder(store, kept =>
    {
        kept.WriteFileFromAnotherVersion();
        Directory.CreateDirectory(kept.NewerPath);
        kept.Load();

        if (kept.Save())
            return "the save reported success";

        var stillVersion = kept.VersionOf(kept.MainPath);

        return stillVersion == KeptVersion
            ? null
            : $"the refused file became version {stillVersion}";
    });

    /// <summary>Runs one scenario in a throwaway folder, so no run touches the operator's own <c>%AppData%</c>.</summary>
    private static string? InAFolder(StoreCase store, Func<IKeptStoreCase, string?> scenario)
    {
        var root = Path.Combine(Path.GetTempPath(), "poolscoreboard-kept-tests", Guid.NewGuid().ToString("n"));
        Directory.CreateDirectory(root);

        try
        {
            return scenario(store.Create(root));
        }
        finally
        {
            try
            {
                Directory.Delete(root, recursive: true);
            }
            catch (IOException)
            {
                // A leftover temp folder is not worth failing a passing test over.
            }
        }
    }

    private static StoreCase[] AllStores =>
    [
        new("history.json", root => new HistoryCase(root)),
        new("match.json", root => new MatchCase(root)),
        new("presets.json", root => new PresetCase(root)),
        new("settings.json", root => new SettingsCase(root)),
        new("roster.json", root => new RosterCase(root))
    ];

    /// <summary>A real 8-ball match played to its target, so the history has something to file.</summary>
    private static GameState FinishedState()
    {
        var manager = new GameManager();
        manager.SetPlayerDetails(isHome: true, "Home", "Team H", 2, null);
        manager.SetPlayerDetails(isHome: false, "Away", "Team A", 2, null);
        manager.InitializeGame(GameType.EightBall, RaceToMode.Split);

        while (manager.GetStateSnapshot().Winner is null)
            manager.AddPoint(isPlayer1: true);

        return manager.GetStateSnapshot();
    }

    /// <summary>Writes a file where the store expects one, creating the folder the store would have made.</summary>
    private static void WriteFile(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path) ?? string.Empty);
        File.WriteAllText(path, text);
    }

    private static int ReadVersion(string path, string property)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.GetProperty(property).GetInt32();
    }

    private sealed class StoreCase
    {
        private readonly Func<string, IKeptStoreCase> _create;

        public StoreCase(string name, Func<string, IKeptStoreCase> create)
        {
            Name = name;
            _create = create;
        }

        public string Name { get; }

        public IKeptStoreCase Create(string root) => _create(root);
    }

    /// <summary>One store, reduced to what the rule looks like from outside it.</summary>
    private interface IKeptStoreCase
    {
        /// <summary>The file this build reads and writes.</summary>
        string MainPath { get; }

        /// <summary>Where the store keeps a file it refused.</summary>
        string NewerPath { get; }

        /// <summary>Seeds the main path with a file as the next build would write it.</summary>
        void WriteFileFromAnotherVersion();

        /// <summary>The read that refuses it.</summary>
        void Load();

        /// <summary>One save through the store, the way the app makes one.</summary>
        bool Save();

        /// <summary>The version the file at <paramref name="path"/> names, read the way its store reads it.</summary>
        int VersionOf(string path);
    }

    private sealed class HistoryCase : IKeptStoreCase
    {
        private readonly MatchHistoryStore _store;

        public HistoryCase(string root) => _store = new MatchHistoryStore(root);

        public string MainPath => _store.HistoryPath;

        public string NewerPath => _store.NewerHistoryPath;

        public void WriteFileFromAnotherVersion() =>
            WriteFile(MainPath, $$"""{ "fileVersion": {{KeptVersion}}, "matches": [] }""");

        public void Load() => _store.Load();

        public bool Save() => _store.TryArchive(FinishedState(), CompletedAt) is not null;

        public int VersionOf(string path) => ReadVersion(path, "fileVersion");
    }

    private sealed class MatchCase : IKeptStoreCase
    {
        private readonly MatchStateStore _store;

        public MatchCase(string root) => _store = new MatchStateStore(root);

        public string MainPath => _store.MatchPath;

        public string NewerPath => _store.NewerMatchPath;

        public void WriteFileFromAnotherVersion() =>
            WriteFile(MainPath, $$"""{ "fileVersion": {{KeptVersion}} }""");

        public void Load() => _store.Load();

        public bool Save() => _store.TrySave(new ResumableMatch { HomeScore = 1 });

        public int VersionOf(string path) => ReadVersion(path, "fileVersion");
    }

    private sealed class PresetCase : IKeptStoreCase
    {
        private readonly SetupPresetStore _store;

        public PresetCase(string root) => _store = new SetupPresetStore(root);

        public string MainPath => _store.PresetsPath;

        public string NewerPath => _store.NewerPresetsPath;

        public void WriteFileFromAnotherVersion() =>
            WriteFile(MainPath, $$"""{ "fileVersion": {{KeptVersion}} }""");

        public void Load() => _store.Load();

        public bool Save() => _store.TryUpsert(new SetupPreset { Name = "House A" }) is not null;

        public int VersionOf(string path) => ReadVersion(path, "fileVersion");
    }

    private sealed class SettingsCase : IKeptStoreCase
    {
        private readonly OperatorSettingsStore _store;

        public SettingsCase(string root) => _store = new OperatorSettingsStore(root);

        public string MainPath => _store.SettingsPath;

        public string NewerPath => _store.NewerSettingsPath;

        public void WriteFileFromAnotherVersion() =>
            WriteFile(MainPath, $$"""{ "version": {{KeptVersion}} }""");

        public void Load() => _store.Load();

        public bool Save() => _store.TrySave(new OperatorProfile(), homeIconDataUri: null, awayIconDataUri: null);

        public int VersionOf(string path) => ReadVersion(path, "version");
    }

    private sealed class RosterCase : IKeptStoreCase
    {
        private readonly PlayerRosterStore _store;

        public RosterCase(string root) => _store = new PlayerRosterStore(root);

        public string MainPath => _store.RosterPath;

        public string NewerPath => _store.NewerRosterPath;

        public void WriteFileFromAnotherVersion() =>
            WriteFile(MainPath, $$"""{ "version": {{KeptVersion}}, "players": [] }""");

        public void Load() => _store.Load();

        public bool Save()
        {
            var roster = new PlayerRoster();
            roster.Remember("Alice", "", 7, "alice");
            return _store.TrySave(roster);
        }

        public int VersionOf(string path) => ReadVersion(path, "version");
    }
}
