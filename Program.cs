using System.Diagnostics;
using Microsoft.Win32;

namespace LeagueFrame;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        if (args.Contains("--self-test")) { SelfTest.Run(); return; }
        if (args.Contains("--quit"))
        {
            if (EventWaitHandle.TryOpenExisting("Local\\LeagueFrame.Exit", out var signal))
            { using (signal) signal.Set(); }
            return;
        }
        using var mutex = new Mutex(true, "Local\\LeagueFrame", out bool first);
        if (!first)
        {
            if (EventWaitHandle.TryOpenExisting("Local\\LeagueFrame.Setup", out var signal))
            { using (signal) signal.Set(); }
            return;
        }
        Application.ThreadException += (_, e) => Log(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log(e.ExceptionObject);
        Effect? effect = null;
        var effectArgument = args.FirstOrDefault(arg => arg.StartsWith("--effect=", StringComparison.OrdinalIgnoreCase));
        if (effectArgument != null && Enum.TryParse<Effect>(effectArgument[9..], true, out var parsed) && Enum.IsDefined(parsed)) effect = parsed;
        using var context = new FrameContext(args.Contains("--demo"), diagnostics: args.Contains("--diagnostics"), effectOverride: effect);
        if (args.Contains("--setup")) context.OpenSetup();
        Application.Run(context);
    }
    internal static void Log(object error)
    {
        try { Directory.CreateDirectory(Settings.DirectoryPath); File.AppendAllText(Path.Combine(Settings.DirectoryPath, "errors.log"), $"{DateTimeOffset.Now:u} {error}\n"); }
        catch { }
    }
}

internal sealed class FrameContext : ApplicationContext
{
    private readonly Settings settings;
    internal readonly FrameForm Frame = new();
    private readonly NotifyIcon tray;
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 50 };
    private readonly AudioMeter audio = new();
    private readonly HealthReader health = new();
    private readonly Native.WinEvent foregroundCallback;
    private readonly nint hook;
    private readonly bool demo;
    private Form? preview;
    private SetupForm? setup;
    private Rectangle lockedGameBounds;
    private Rectangle lockedScreenBounds;
    private nint target;
    private nint originalStyle;
    private Rectangle originalBounds;
    private DateTime nextScan;
    private bool cleaned;
    private readonly EventWaitHandle? exitSignal;
    private readonly EventWaitHandle? setupSignal;
    private readonly bool diagnostics;
    private DateTime nextDiagnostic;
    internal string Status { get; private set; } = "Waiting for a game";
    internal nint Target => target;

    internal FrameContext(bool demoMode = false, bool test = false, bool diagnostics = false, Effect? effectOverride = null, Settings? initialSettings = null)
    {
        settings = initialSettings ?? (test ? new Settings() : Settings.Load());
        if (effectOverride.HasValue) settings.Effect = effectOverride.Value;
        this.diagnostics = diagnostics;
        if (!test) exitSignal = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\LeagueFrame.Exit");
        if (!test) setupSignal = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\LeagueFrame.Setup");
        demo = demoMode;
        foregroundCallback = (_, _, _, _, _, _, _) => UpdateFrame();
        hook = Native.SetWinEventHook(3, 3, 0, foregroundCallback, 0, 0, 0);
        tray = new NotifyIcon { Icon = SystemIcons.Application, Text = "League Frame — waiting for a game", Visible = !test };
        BuildMenu();
        tray.DoubleClick += (_, _) => OpenSetup();
        timer.Tick += (_, _) => Tick();
        if (!test) timer.Start();
        if (demo) OpenPreview();
        if (!test) tray.ShowBalloonTip(3500, "League Frame is running", "Choose Windowed / 1920×1080 in League. Right-click this tray icon for effects, a preview, or Exit.", ToolTipIcon.Info);
    }

    private void BuildMenu()
    {
        var menu = new ContextMenuStrip();
        var status = new ToolStripMenuItem(Status) { Enabled = false };
        menu.Items.Add(status);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Set game position…", null, (_, _) => OpenSetup());
        var enabled = new ToolStripMenuItem("Enable automatic framing") { Checked = settings.Enabled, CheckOnClick = true };
        enabled.CheckedChanged += (_, _) => { settings.Enabled = enabled.Checked; Save(); if (!settings.Enabled) Detach(); };
        menu.Items.Add(enabled);
        var effects = new ToolStripMenuItem("Surroundings");
        foreach (var (effect, label) in new[] { (Effect.Black, "Pure black"), (Effect.Aurora, "Slow aurora"), (Effect.Audio, "Audio-reactive aurora"), (Effect.Health, "Champion health") })
        {
            var item = new ToolStripMenuItem(label) { Checked = settings.Effect == effect, Tag = effect };
            item.Click += (_, _) =>
            {
                settings.Effect = effect;
                foreach (ToolStripMenuItem sibling in effects.DropDownItems) sibling.Checked = Equals(sibling.Tag, effect);
                Save();
            };
            effects.DropDownItems.Add(item);
        }
        menu.Items.Add(effects);
        var brightness = new ToolStripMenuItem("Effect brightness");
        foreach (int value in new[] { 15, 35, 60, 100 })
        {
            var item = new ToolStripMenuItem($"{value}%") { Checked = settings.Brightness == value, Tag = value };
            item.Click += (_, _) => { settings.Brightness = value; foreach (ToolStripMenuItem sibling in brightness.DropDownItems) sibling.Checked = Equals(sibling.Tag, value); Save(); };
            brightness.DropDownItems.Add(item);
        }
        menu.Items.Add(brightness);
        menu.Items.Add("Preview (close with Alt+F4)", null, (_, _) => OpenPreview());
        var startup = new ToolStripMenuItem("Start with Windows") { CheckOnClick = true };
        using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run")) startup.Checked = key?.GetValue("LeagueFrame") != null;
        startup.Click += (_, _) =>
        {
            try
            {
                using var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
                if (startup.Checked) key.SetValue("LeagueFrame", $"\"{Environment.ProcessPath}\""); else key.DeleteValue("LeagueFrame", false);
            }
            catch (Exception ex) { startup.Checked = !startup.Checked; Program.Log(ex); tray.ShowBalloonTip(3000, "Startup setting could not be saved", ex.Message, ToolTipIcon.Warning); }
        };
        menu.Items.Add(startup);
        menu.Items.Add("Open settings folder", null, (_, _) => { Directory.CreateDirectory(Settings.DirectoryPath); Process.Start(new ProcessStartInfo(Settings.DirectoryPath) { UseShellExecute = true }); });
        menu.Items.Add("Exit", null, (_, _) => ExitThread());
        menu.Opening += (_, _) => status.Text = Status;
        tray.ContextMenuStrip = menu;
    }
    private void Save() { try { settings.Save(); } catch (Exception ex) { Program.Log(ex); } }

    private bool MatchActive()
    {
        if (target != 0 && Native.IsWindow(target) && (preview == null || target != preview.Handle)) return true;
        var processes = Process.GetProcessesByName("League of Legends");
        try { return processes.Length > 0; }
        finally { foreach (var process in processes) process.Dispose(); }
    }
    internal void OpenSetup()
    {
        if (setup is { IsDisposed: false }) { setup.Activate(); return; }
        setup = new SetupForm(settings, MatchActive, (screen, point) =>
        {
            if (MatchActive()) throw new InvalidOperationException("Position is locked while a game is running.");
            // Save a copy first so a failed write cannot silently change the active settings.
            var saved = new Settings { Enabled = settings.Enabled, Effect = settings.Effect, Brightness = settings.Brightness, Width = settings.Width, Height = settings.Height, MonitorDevice = screen.DeviceName, OffsetX = point.X, OffsetY = point.Y };
            saved.Save();
            settings.MonitorDevice = saved.MonitorDevice;
            settings.OffsetX = saved.OffsetX;
            settings.OffsetY = saved.OffsetY;
            if (preview is { IsDisposed: false }) Attach(preview.Handle);
        });
        setup.Show();
    }

    private void OpenPreview()
    {
        if (preview != null && !preview.IsDisposed) { preview.Activate(); return; }
        preview = new Form { Text = "League Frame preview — Alt+Tab to test; Alt+F4 to close", BackColor = Color.FromArgb(13, 21, 30), ForeColor = Color.Gainsboro, ClientSize = new Size(1920, 1080), StartPosition = FormStartPosition.CenterScreen };
        preview.Controls.Add(new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Segoe UI", 22), Text = "LEAGUE FRAME\n\nThis area represents your 1920 × 1080 game.\n\nAlt+Tab: surroundings disappear\nSwitch back: surroundings return\nAlt+F4: close preview\n\nChoose an effect from the tray icon." });
        var openedPreview = preview;
        preview.FormClosed += (_, _) =>
        {
            if (target != 0 && target == openedPreview.Handle) Detach();
            preview = null;
            if (demo) ExitThread();
        };
        preview.Show();
        Attach(preview.Handle);
        UpdateFrame();
        nextScan = DateTime.MinValue;
    }

    internal void Tick()
    {
        try
        {
            if (exitSignal?.WaitOne(0) == true) { ExitThread(); return; }
            if (setupSignal?.WaitOne(0) == true) OpenSetup();
            if (target != 0 && (!Native.IsWindow(target) || !Native.IsWindowVisible(target))) Detach();
            if (settings.Enabled && target == 0 && DateTime.UtcNow >= nextScan)
            {
                nextScan = DateTime.UtcNow.AddSeconds(1);
                if (preview != null && !preview.IsDisposed) Attach(preview.Handle);
                else if (!demo)
                {
                    foreach (var process in Process.GetProcessesByName("League of Legends"))
                    {
                        using (process)
                        {
                            try { if (process.MainWindowHandle != 0 && Native.IsWindowVisible(process.MainWindowHandle)) { Attach(process.MainWindowHandle); break; } }
                            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
                        }
                    }
                }
            }
            UpdateFrame();
            if (diagnostics && DateTime.UtcNow >= nextDiagnostic)
            {
                nextDiagnostic = DateTime.UtcNow.AddMilliseconds(500);
                Directory.CreateDirectory(Settings.DirectoryPath);
                Native.GetWindowRect(target, out var gameBounds);
                Native.GetClientRect(target, out var clientBounds);
                File.WriteAllText(Path.Combine(Settings.DirectoryPath, "diagnostics.json"), System.Text.Json.JsonSerializer.Serialize(new
                {
                    time = DateTimeOffset.Now, status = Status, target = target.ToInt64(), foreground = Native.GetForegroundWindow().ToInt64(),
                    frameVisible = Frame.Visible, frameHandle = Frame.IsHandleCreated ? Frame.Handle.ToInt64() : 0,
                    frameNativeVisible = Frame.IsHandleCreated && Native.IsWindowVisible(Frame.Handle),
                    game = new { x = gameBounds.Left, y = gameBounds.Top, width = gameBounds.Right - gameBounds.Left, height = gameBounds.Bottom - gameBounds.Top },
                    client = new { width = clientBounds.Right, height = clientBounds.Bottom },
                    frame = new { x = Frame.Left, y = Frame.Top, width = Frame.Width, height = Frame.Height },
                    effect = settings.Effect.ToString(), health = health.Health, healthAvailable = health.Available, audio = Frame.Level
                }, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
            }
            if (!Frame.Visible || settings.Effect == Effect.Black) return;
            if (settings.Effect == Effect.Audio) Frame.Level = Frame.Level * 0.65f + audio.Read() * 0.35f;
            if (settings.Effect == Effect.Health && preview == null) health.Poll();
            Frame.Health = health.Health;
            Frame.Invalidate();
        }
        catch (Exception ex) { Frame.Hide(); Program.Log(ex); }
    }

    internal void Attach(nint hwnd)
    {
        Detach();
        if (!Native.GetWindowRect(hwnd, out var bounds)) return;
        originalBounds = bounds.Rectangle;
        originalStyle = Native.GetWindowLongPtr(hwnd, Native.Style);
        var screen = Screen.AllScreens.FirstOrDefault(s => s.DeviceName == settings.MonitorDevice) ?? Screen.FromHandle(hwnd);
        lockedScreenBounds = screen.Bounds;
        lockedGameBounds = Layout.Place(screen.Bounds, new Size(settings.Width, settings.Height), settings.MonitorDevice == null ? null : new Point(settings.OffsetX, settings.OffsetY));
        target = hwnd;
        health.Reset();
    }
    internal void UpdateFrame()
    {
        // The frame never activates or becomes an Alt+Tab target. Hide before doing any work on focus loss.
        if (!settings.Enabled || target == 0 || Native.GetForegroundWindow() != target || Native.IsIconic(target) || !Native.IsWindowVisible(target))
        {
            Frame.Hide();
            Status = target == 0 ? "Waiting for a game" : "Game in background — frame hidden";
            return;
        }
        // Freeze placement for this attachment. Focus changes and game move requests
        // cannot move it to another monitor or change the saved pre-game position.
        Rectangle screen = lockedScreenBounds;
        var desired = lockedGameBounds;
        if (!Screen.AllScreens.Any(s => s.Bounds == screen))
        {
            // Recover onto an available monitor if a display is unplugged mid-game.
            screen = Screen.FromHandle(target).Bounds;
            desired = Layout.Place(screen, desired.Size, new Point(desired.X - lockedScreenBounds.X, desired.Y - lockedScreenBounds.Y));
            lockedScreenBounds = screen;
            lockedGameBounds = desired;
        }
        var style = Native.GetWindowLongPtr(target, Native.Style);
        if ((style.ToInt64() & Native.Decorations) != 0)
            Native.SetWindowLongPtr(target, Native.Style, new nint(style.ToInt64() & ~Native.Decorations));
        if (!Native.GetWindowRect(target, out var current)) { Frame.Hide(); return; }
        if (current.Rectangle != desired || style.ToInt64() != (style.ToInt64() & ~Native.Decorations))
            Native.SetWindowPos(target, 0, desired.X, desired.Y, desired.Width, desired.Height, Native.NoActivate | Native.NoZOrder | Native.FrameChanged);
        // Use the actual game rectangle even if Windows/the game rejects a resize.
        if (!Native.GetWindowRect(target, out current)) { Frame.Hide(); return; }
        if (!Native.GetClientRect(target, out var client) || client.Right > desired.Width + 2 || client.Bottom > desired.Height + 2)
        {
            Frame.Hide(); Status = "Set League to Windowed / 1920×1080"; return;
        }
        Frame.Place(screen, current.Rectangle);
        bool appearanceChanged = Frame.Effect != settings.Effect || Frame.Brightness != settings.Brightness;
        Frame.Effect = settings.Effect;
        Frame.Brightness = settings.Brightness;
        if (appearanceChanged) Frame.Invalidate();
        // Recheck focus after positioning: never deliberately display over a different app.
        if (Native.GetForegroundWindow() != target) { Frame.Hide(); return; }
        Frame.Reveal();
        Status = $"Framing {client.Right}×{client.Bottom} — {settings.Effect}";
        tray.Text = $"League Frame — {settings.Effect}";
    }
    internal void Detach()
    {
        Frame.Hide();
        var old = target;
        target = 0;
        if (old != 0 && Native.IsWindow(old))
        {
            Native.SetWindowLongPtr(old, Native.Style, originalStyle);
            Native.SetWindowPos(old, 0, originalBounds.X, originalBounds.Y, originalBounds.Width, originalBounds.Height, Native.NoActivate | Native.NoZOrder | Native.FrameChanged);
        }
        health.Reset();
        Status = "Waiting for a game";
    }
    protected override void ExitThreadCore() { Cleanup(); base.ExitThreadCore(); }
    private void Cleanup()
    {
        if (cleaned) return;
        cleaned = true;
        timer.Stop();
        if (hook != 0) Native.UnhookWinEvent(hook);
        Detach();
        tray.Visible = false;
        preview?.Dispose();
        setup?.Dispose();
        Frame.Dispose();
        audio.Dispose();
        health.Dispose();
        timer.Dispose();
        tray.Dispose();
        exitSignal?.Dispose();
        setupSignal?.Dispose();
    }
    protected override void Dispose(bool disposing) { if (disposing) Cleanup(); base.Dispose(disposing); }
}

internal static class Layout
{
    internal static Rectangle Center(Rectangle screen, Size desired)
        => Place(screen, desired, null);

    internal static Rectangle Place(Rectangle screen, Size desired, Point? offset)
    {
        int width = Math.Min(screen.Width, desired.Width), height = Math.Min(screen.Height, desired.Height);
        int x = offset.HasValue ? Math.Clamp(offset.Value.X, 0, screen.Width - width) : (screen.Width - width) / 2;
        int y = offset.HasValue ? Math.Clamp(offset.Value.Y, 0, screen.Height - height) : (screen.Height - height) / 2;
        return new Rectangle(screen.X + x, screen.Y + y, width, height);
    }
}
