namespace EasyClipboard;

internal static class Program
{
    private const string ActivationEvent = "Local\\EasyClipboard.Activate";
    internal const string AppearanceFile = "appearance.txt";
    internal static string Appearance { get; private set; } = "Dark";
    internal static bool LightTheme { get; private set; }

    [STAThread]
    private static void Main(string[] args)
    {
        if (args.Length == 0 && EventWaitHandle.TryOpenExisting(ActivationEvent, out var running))
        {
            using (running) running.Set();
            return;
        }
        Run(args);
    }

    private static void Run(string[] args)
    {
        Velopack.VelopackApp.Build().Run();
        ApplicationConfiguration.Initialize();
        var previewMode = args is ["--preview"] or ["--preview-light"];
        var demoRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EasyClipboard.Demo");
        Appearance = previewMode ? args[0] == "--preview-light" ? "Light" : "Dark"
            : ReadAppearance(args is ["--demo"] or ["--demo-tour"] ? demoRoot : LocalFiles.DefaultRoot);
        ApplyAppearance(Appearance);
        // --demo-tour: the demo, but the first-time tour opens on every launch.
        if (args is ["--demo"] or ["--demo-tour"])
        {
            using var demo = new MainWindow(demoRoot, demo: true, tour: args[0] == "--demo-tour");
            Application.Run(demo);
            // Applying a theme restarts the window; stay in the same demo mode with its own theme file.
            if (demo.RestartRequested || demo.ThemeSwitchRequested) System.Diagnostics.Process.Start(Application.ExecutablePath, args[0]);
            return;
        }
        if (previewMode)
        {
            var folder = Path.Combine(Environment.CurrentDirectory, ".tools", "preview");
            Directory.CreateDirectory(folder);
            var preview = new MainWindow(Path.Combine(folder, "data"));
            preview.Shown += (_, _) => preview.BeginInvoke((Action)(() =>
            {
                using var bitmap = new Bitmap(preview.Width, preview.Height);
                preview.DrawToBitmap(bitmap, preview.ClientRectangle with { Width = preview.Width, Height = preview.Height });
                bitmap.Save(Path.Combine(folder, LightTheme ? "window-light.png" : "window.png"), System.Drawing.Imaging.ImageFormat.Png);
                preview.FinishPreview();
            }));
            Application.Run(preview);
            return;
        }
        var startReceiving = args.Length == 1 && args[0] == "--start-receiving";
        if (args.Length != 0 && !startReceiving) return;
        using var mutex = new Mutex(true, "Local\\EasyClipboard.Receiver", out var first);
        if (!first)
        {
            for (var attempt = 0; attempt < 10; attempt++)
            {
                if (EventWaitHandle.TryOpenExisting(ActivationEvent, out var running))
                {
                    using (running) running.Set();
                    return;
                }
                Thread.Sleep(50);
            }
            MessageBox.Show("An older EasyClipboard instance may still be running. Open it from the system tray.", "EasyClipboard");
            return;
        }
        var restart = false;
        var rebuild = false;
        var resumeReceiving = false;
        try
        {
            using var activate = new EventWaitHandle(false, EventResetMode.AutoReset, ActivationEvent);
            var context = new ApplicationContext();
            MainWindow current = null!;
            // Theme switch: build the new window first, show it on top in the same place, then let the old one close
            // behind it. No relaunch and no empty gap; receiving resumes once the old window has released the port.
            void Watch(MainWindow window)
            {
                window.ThemeSwitch += () =>
                {
                    ApplyAppearance(ReadAppearance(LocalFiles.DefaultRoot));
                    var next = new MainWindow(rebuilt: true) { StartPosition = FormStartPosition.Manual, Bounds = window.LastBounds, WindowState = window.LastState };
                    _ = next.Handle;
                    Watch(next);
                    if (window.ResumeReceivingAfterRestart) window.FormClosed += (_, _) => next.StartReceivingSoon();
                    current = next;
                    context.MainForm = next; // so closing the old window doesn't end the app
                    next.Show();
                    window.Hide();
                    window.Close();
                };
            }
            current = new MainWindow(startReceiving: startReceiving);
            Watch(current);
            _ = current.Handle;
            context.MainForm = current;
            current.CheckOnLaunch();
            var listener = ThreadPool.RegisterWaitForSingleObject(activate,
                (_, _) => current.RequestActivation(), null, Timeout.Infinite, executeOnlyOnce: false);
            try
            {
                Application.Run(context);
                restart = current.RestartRequested;
                rebuild = current.RebuildRequested;
                resumeReceiving = current.ResumeReceivingAfterRestart;
            }
            finally { listener.Unregister(null); current.Dispose(); }
        }
        catch (Exception)
        {
            MessageBox.Show("EasyClipboard could not start. Check access to %LOCALAPPDATA%\\EasyClipboard. Your existing data has not been reset.", "EasyClipboard", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        if (restart)
        {
            mutex.ReleaseMutex();
            mutex.Dispose();
            RestartApp(rebuild, resumeReceiving);
        }
    }

    // Colours are read when a window is built, so set these before building one.
    internal static void ApplyAppearance(string appearance)
    {
        Appearance = appearance;
        LightTheme = appearance == "Light" || appearance == "System" &&
            Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "AppsUseLightTheme", 1) is not 0;
        if (!SystemInformation.HighContrast)
            Application.SetColorMode(LightTheme ? SystemColorMode.Classic : SystemColorMode.Dark);
    }

    private static string ReadAppearance(string root)
    {
        var fallback = File.Exists(Path.Combine(root, "light-theme")) ? "Light" : "Dark";
        try
        {
            return File.ReadAllText(Path.Combine(root, AppearanceFile)).Trim() switch
            {
                "Dark" => "Dark",
                "Light" => "Light",
                "System" => "System",
                _ => fallback
            };
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return fallback;
        }
    }

    private static void RestartApp(bool rebuild, bool resumeReceiving)
    {
        var sourceRoot = Environment.GetEnvironmentVariable("EASYCLIPBOARD_SOURCE_ROOT");
        var executable = Application.ExecutablePath;
        var launcher = sourceRoot is null ? null : Path.Combine(sourceRoot, "scripts", "run.ps1");
        if (rebuild && File.Exists(launcher) && string.Equals(executable,
            Path.Combine(sourceRoot!, "src", "EasyClipboard", "bin", "Release", "net10.0-windows10.0.22621.0", "EasyClipboard.exe"),
            StringComparison.OrdinalIgnoreCase))
        {
            var build = new System.Diagnostics.ProcessStartInfo("powershell.exe") { WorkingDirectory = sourceRoot!, CreateNoWindow = true };
            foreach (var arg in new[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", launcher! })
                build.ArgumentList.Add(arg);
            if (resumeReceiving) build.ArgumentList.Add("-StartReceiving");
            System.Diagnostics.Process.Start(build);
            return;
        }
        System.Diagnostics.Process.Start(executable, resumeReceiving ? "--start-receiving" : "");
    }
}
