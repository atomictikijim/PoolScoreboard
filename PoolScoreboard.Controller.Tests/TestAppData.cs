using System.IO;
using System.Runtime.CompilerServices;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// Points this process's <c>APPDATA</c> at a throwaway folder before any test can resolve it, so a store built with the
/// app's default root writes there instead of into the operator's own <c>%APPDATA%\PoolScoreboard</c> — the one folder
/// this project must never touch from a test. The shell's real path is read first, because it is the folder this whole
/// class exists to keep a run away from.
/// <para>
/// A module initializer rather than something each test does, because the guard has to hold for the test that does not
/// exist yet: a new store with a default root, or a fact that forgets to hand one in, finds the folder already moved.
/// </para>
/// </summary>
internal static class TestAppData
{
    /// <summary>The operator's folder as the shell reports it, read before the redirect so a guard can refuse it.</summary>
    internal static string OperatorFolder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PoolScoreboard");

    /// <summary>Where this run's writes land instead: a fresh folder under the system temp folder, removed at exit.</summary>
    internal static string ThrowawayFolder { get; } =
        Path.Combine(Path.GetTempPath(), "PoolScoreboard-tests", Guid.NewGuid().ToString("N"));

    [ModuleInitializer]
    internal static void Redirect()
    {
        Directory.CreateDirectory(ThrowawayFolder);
        Environment.SetEnvironmentVariable("APPDATA", ThrowawayFolder);

        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            try
            {
                Directory.Delete(ThrowawayFolder, recursive: true);
            }
            catch
            {
                // A leftover folder under the system temp folder is not worth failing a run for.
            }
        };
    }
}
