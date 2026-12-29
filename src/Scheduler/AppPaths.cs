namespace Scheduler;

/// <summary>
/// Where the app keeps its per-user files (database, window settings): Documents/Scheduler, easy
/// to find and back up, and not next to the executable, which may be read-only once installed. The
/// SCHEDULER_DATA_DIR environment variable points a test run at a different folder.
/// </summary>
internal static class AppPaths
{
    public static string DataDirectory { get; } =
        Environment.GetEnvironmentVariable("SCHEDULER_DATA_DIR") is { Length: > 0 } folder
            ? folder
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Scheduler");
}
