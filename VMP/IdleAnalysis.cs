using System.Diagnostics;
using System.IO;

namespace VMP;

/// <summary>
/// Intro and credits analysis ahead of time, so markers are ready before a video is first
/// played. A Windows scheduled task ("when the computer is idle") starts the hidden mode
/// <c>VMP.exe --analyze-library</c>; it works through the library folders, newest files
/// first, and saves each result at once. It stops as soon as VMP opens, so it never competes
/// with playback; the next idle run carries on. Play-time analysis remains the fallback.
/// </summary>
internal static class IdleAnalysis
{
    public const string Argument = "--analyze-library";
    private const string TaskName = "VMP analyse new videos";
    private const int IdleMinutes = 10;

    public static void RunLibrary()
    {
        using var alone = new Mutex(true, "VLCNext.LibraryAnalysis", out bool first);
        if (!first || IsVmpOpen())
            return;

        using var cts = new CancellationTokenSource();
        using var watch = new Timer(_ =>
        {
            try { if (IsVmpOpen()) cts.Cancel(); }
            catch (ObjectDisposedException) { }  // the run already ended
        }, null, 2000, 2000);

        foreach (string file in LibraryVideos(SettingsStore.Load().Library.Folders))
        {
            if (cts.IsCancellationRequested)
                return;
            if (!MainWindow.NeedsSectionAnalysis(file, MarkerStore.TryLoad(file)))
                continue;

            try
            {
                IntroCreditsDetector.Result result = IntroCreditsDetector.Analyze(file, cts.Token);
                if (result.Markers != null)
                    MarkerStore.TrySave(result.Markers);
                Debug.WriteLine($"[VMP.IdleAnalysis] {file}: {result.Message}");
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    // The normal app holds this mutex for as long as it runs.
    private static bool IsVmpOpen()
    {
        if (!Mutex.TryOpenExisting("VLCNext.FirstCopy", out Mutex? mutex))
            return false;
        mutex.Dispose();
        return true;
    }

    // Newest first: a file just added is the one most likely to be watched next.
    private static IEnumerable<string> LibraryVideos(IEnumerable<string> roots)
    {
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.Hidden | FileAttributes.System
        };
        var files = new List<FileInfo>();
        foreach (string root in roots)
        {
            try
            {
                if (Directory.Exists(root))
                    files.AddRange(Directory.EnumerateFiles(root, "*", options).Where(MediaLibrary.IsVideo).Select(path => new FileInfo(path)));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Debug.WriteLine($"[VMP.IdleAnalysis] could not list {root}: {ex.Message}");
            }
        }

        return files.OrderByDescending(file => file.LastWriteTimeUtc).Select(file => file.FullName)
            .Distinct(StringComparer.OrdinalIgnoreCase);
    }

    // ---- the scheduled task (Settings > Library and data) ----

    public static bool IsScheduled() => RunSchtasks("/Query", "/TN", TaskName) == 0;

    /// <summary>Adds or removes the task. Returns false when Windows refused.</summary>
    public static bool SetScheduled(bool on)
    {
        if (!on)
            return !IsScheduled() || RunSchtasks("/Delete", "/TN", TaskName, "/F") == 0;

        string? exe = Environment.ProcessPath;
        return exe != null &&
               RunSchtasks("/Create", "/TN", TaskName, "/SC", "ONIDLE", "/I", IdleMinutes.ToString(),
                   "/TR", $"\"{exe}\" {Argument}", "/F") == 0;
    }

    private static int RunSchtasks(params string[] args)
    {
        var info = new ProcessStartInfo("schtasks.exe")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (string arg in args)
            info.ArgumentList.Add(arg);

        try
        {
            using Process process = Process.Start(info)!;
            Task<string> outputTask = process.StandardOutput.ReadToEndAsync();
            Task<string> errorTask = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(10_000))
            {
                try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
                Debug.WriteLine("[VMP.IdleAnalysis] schtasks timed out");
                return -1;
            }

            Task.WhenAll(outputTask, errorTask).Wait(2_000);
            string error = errorTask.IsCompletedSuccessfully ? errorTask.Result : string.Empty;
            if (process.ExitCode != 0 && args[0] != "/Query")
                Debug.WriteLine("[VMP.IdleAnalysis] schtasks failed: " + error.Trim());
            return process.ExitCode;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Debug.WriteLine("[VMP.IdleAnalysis] schtasks could not run: " + ex.Message);
            return -1;
        }
    }
}
