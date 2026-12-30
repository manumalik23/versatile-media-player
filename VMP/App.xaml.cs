using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace VMP
{
    /// <summary>
    /// Interaction logic for App.xaml
    /// </summary>
    public partial class App : Application
    {
        internal const string OpenFilesPipe = "VLCNext.OpenFiles";
        private Mutex? _firstCopy;

        internal bool IsFirstCopy => _firstCopy != null;

        protected override void OnStartup(StartupEventArgs e)
        {
            DispatcherUnhandledException += OnDispatcherUnhandledException;
            AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
            TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

            // Developer tool: "VMP.exe --analyze results.json file1 file2 …" runs the intro
            // and credits detector on each file, writes the results and exits (no window).
            if (e.Args.Length >= 3 && e.Args[0] == "--analyze")
            {
                AnalyzeFiles(e.Args[1], e.Args.Skip(2).ToArray());
                Shutdown();
                return;
            }

            // Started by the idle scheduled task: analyse the library ahead of time (no window).
            if (e.Args.Length == 1 && e.Args[0] == IdleAnalysis.Argument)
            {
                IdleAnalysis.RunLibrary();
                Shutdown();
                return;
            }

            string[] paths = VMP.MainWindow.OpenablePaths(e.Args);
            var mutex = new Mutex(true, "VLCNext.FirstCopy", out bool isFirst);
            if (isFirst)
            {
                _firstCopy = mutex;
            }
            else
            {
                // Holding the handle would stop a later copy becoming the first one.
                mutex.Dispose();
                if (paths.Length > 0 && HandToFirstCopy(paths))
                {
                    Shutdown();
                    return;
                }
            }

            // The theme's brushes must exist before the first window loads its XAML.
            ThemeManager.Apply(SettingsStore.Load().Interface);
            base.OnStartup(e);
        }

        // Explorer starts one copy per file for "Open with", so the first copy takes them all.
        // A copy started with no files keeps its own window, as before.
        private static bool HandToFirstCopy(string[] paths)
        {
            try
            {
                using var pipe = new NamedPipeClientStream(".", OpenFilesPipe, PipeDirection.Out, PipeOptions.CurrentUserOnly);
                // The first copy listens once its window loads: 24 seconds on a fresh install.
                pipe.Connect(60000);
                using var writer = new StreamWriter(pipe);
                writer.Write(string.Join('\n', paths));
                return true;
            }
            catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException)
            {
                return false;
            }
        }

        private static void AnalyzeFiles(string outputFile, string[] files)
        {
            var results = new List<object>();
            foreach (string file in files)
            {
                var clock = Stopwatch.StartNew();
                IntroCreditsDetector.Result result = IntroCreditsDetector.Analyze(Path.GetFullPath(file), CancellationToken.None);
                SectionMarkers? m = result.Markers;
                results.Add(new
                {
                    File = file,
                    Seconds = Math.Round(clock.Elapsed.TotalSeconds, 1),
                    IntroStart = m?.IntroStartMs / 1000.0,
                    IntroEnd = m?.IntroEndMs / 1000.0,
                    IntroConfidence = m?.IntroConfidence,
                    CreditsStart = m?.CreditsStartMs / 1000.0,
                    CreditsEnd = m?.CreditsEndMs / 1000.0,
                    CreditsConfidence = m?.CreditsConfidence,
                    result.Message
                });
            }

            File.WriteAllText(outputFile, JsonSerializer.Serialize(results, new JsonSerializerOptions { WriteIndented = true }));
        }

        private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            LogUnhandledException("Dispatcher", e.Exception);
            if (MainWindow is { IsLoaded: true })
                e.Handled = true;
        }

        private static void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e) =>
            LogUnhandledException("AppDomain", e.ExceptionObject as Exception ?? new Exception(e.ExceptionObject?.ToString() ?? "Unknown error"));

        private static void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
        {
            LogUnhandledException("TaskScheduler", e.Exception);
            e.SetObserved();
        }

        private static void LogUnhandledException(string source, Exception ex)
        {
            string entry = $"[{DateTime.UtcNow:O}] [{source}] {ex}{Environment.NewLine}";
            Debug.WriteLine("[VMP.App] Unhandled exception: " + entry);
            try
            {
                string folder = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "VLCNext");
                Directory.CreateDirectory(folder);
                File.AppendAllText(Path.Combine(folder, "crash.log"), entry);
            }
            catch (Exception)
            {
                // Logging must never throw inside a crash handler.
            }
        }
    }
}
