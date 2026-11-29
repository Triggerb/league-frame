using System.Text.Json;

namespace LeagueFrame;

internal static class SelfTest
{
    internal static void Run()
    {
        var results = new List<string>();
        string output = Path.Combine(AppContext.BaseDirectory, "test-results");
        Directory.CreateDirectory(output);
        using var host = new Form { Text = "League Frame integration checks", Size = new Size(480, 220) };
        host.Shown += async (_, _) =>
        {
            try
            {
                // Wait for explicit foreground activation by the test runner/UI automation.
                // Windows correctly prevents a background-launched process from stealing focus.
                for (int attempt = 0; Native.GetForegroundWindow() != host.Handle && attempt < 600; attempt++) await Task.Delay(100);
                if (Native.GetForegroundWindow() != host.Handle) throw new InvalidOperationException("Activate the integration checks window to run focus tests.");
                void Check(bool condition, string message)
                {
                    if (!condition) throw new InvalidOperationException(message);
                    results.Add("PASS: " + message);
                }
                Check(Layout.Center(new Rectangle(0, 0, 3840, 2160), new Size(1920, 1080)) == new Rectangle(960, 540, 1920, 1080), "4K screen centers a 1920×1080 physical-pixel game");
                Check(Layout.Center(new Rectangle(-3840, 120, 3840, 2160), new Size(1920, 1080)) == new Rectangle(-2880, 660, 1920, 1080), "Negative monitor coordinates and vertical offsets");
                Check(Layout.Center(new Rectangle(0, 0, 1280, 720), new Size(1920, 1080)) == new Rectangle(0, 0, 1280, 720), "Smaller monitors clamp the game to the screen");
                Check(Layout.Place(new Rectangle(0, 0, 3840, 2160), new Size(1920, 1080), new Point(70, 130)) == new Rectangle(70, 130, 1920, 1080), "Custom position replaces centering");
                Check(Layout.Place(new Rectangle(-3840, 120, 3840, 2160), new Size(1920, 1080), new Point(70, 130)) == new Rectangle(-3770, 250, 1920, 1080), "Custom position respects monitor origins");
                Check(Layout.Place(new Rectangle(0, 0, 2560, 1440), new Size(1920, 1080), new Point(9999, -10)) == new Rectangle(640, 0, 1920, 1080), "Custom position stays fully inside a changed display size");
                var savedPlacement = new Settings { MonitorDevice = Screen.PrimaryScreen!.DeviceName, OffsetX = 37, OffsetY = 91 };
                var roundtrip = JsonSerializer.Deserialize<Settings>(JsonSerializer.Serialize(savedPlacement))!;
                Check(roundtrip.MonitorDevice == savedPlacement.MonitorDevice && roundtrip.OffsetX == 37 && roundtrip.OffsetY == 91, "Monitor and position survive settings serialization");
                bool simulatedMatch = false;
                using (var setup = new SetupForm(savedPlacement, () => simulatedMatch, (_, _) => { }))
                {
                    setup.Show();
                    await Task.Delay(50);
                    Check(setup.EditingEnabled, "Setup allows editing before a match");
                    simulatedMatch = true;
                    await Task.Delay(400);
                    Check(!setup.EditingEnabled && !setup.Canvas.Enabled, "Setup automatically locks when a game starts");
                    simulatedMatch = false;
                    await Task.Delay(400);
                    Check(setup.EditingEnabled && setup.Canvas.Enabled, "Setup unlocks when the game ends");
                    using var bitmap = new Bitmap(setup.Width, setup.Height);
                    setup.DrawToBitmap(bitmap, new Rectangle(0, 0, bitmap.Width, bitmap.Height));
                    bitmap.Save(Path.Combine(output, "Setup.png"));
                    setup.Close();
                }
                using var context = new FrameContext(test: true);
                using var game = new Form { Text = "Mock game", ClientSize = new Size(800, 450) };
                game.Show();
                game.Activate();
                await Task.Delay(200);
                Native.GetWindowRect(game.Handle, out var initial);
                var style = Native.GetWindowLongPtr(game.Handle, Native.Style);
                context.Attach(game.Handle);
                context.UpdateFrame();
                await Task.Delay(100);
                Check(Native.GetForegroundWindow() == game.Handle, "Showing the frame does not steal game focus");
                Check(context.Frame.Visible, "Frame appears when the game has focus");
                Check(!context.Frame.ShowInTaskbar, "Frame has no taskbar/Alt+Tab entry");
                Native.GetClientRect(game.Handle, out var client);
                var expected = Layout.Center(Screen.FromHandle(game.Handle).Bounds, new Size(1920, 1080));
                Check(client.Right == expected.Width && client.Bottom == expected.Height, "Game client has the requested physical-pixel dimensions");
                var region = context.Frame.Region!;
                var center = new Point(expected.X - context.Frame.Left + expected.Width / 2, expected.Y - context.Frame.Top + expected.Height / 2);
                Check(!region.IsVisible(center), "Frame has a real window-region hole over the game");
                host.Activate();
                await Task.Delay(120);
                Check(!context.Frame.Visible, "Foreground event automatically hides the frame when switching apps");
                game.Activate();
                await Task.Delay(120);
                Check(context.Frame.Visible, "Foreground event automatically restores the frame when switching back");
                game.WindowState = FormWindowState.Minimized;
                await Task.Delay(120);
                context.UpdateFrame();
                Check(!context.Frame.Visible, "Minimized game hides the frame");
                game.WindowState = FormWindowState.Normal;
                game.Activate();
                await Task.Delay(120);
                context.UpdateFrame();
                Check(context.Frame.Visible, "Restored game brings the frame back");
                // Exercise rendering without depending on a running League installation.
                using (var rendering = new FrameForm())
                {
                    rendering.Place(new Rectangle(0, 0, 1280, 720), new Rectangle(320, 180, 640, 360));
                    foreach (Effect effect in Enum.GetValues<Effect>())
                    {
                        rendering.Effect = effect;
                        rendering.Level = 0.8f;
                        rendering.Health = 0.2f;
                        using var bitmap = new Bitmap(1280, 720);
                        rendering.DrawToBitmap(bitmap, new Rectangle(0, 0, 1280, 720));
                        bitmap.Save(Path.Combine(output, $"{effect}.png"));
                    }
                    Check(true, "All four effect renderers complete successfully");
                }
                using (var audio = new AudioMeter())
                {
                    float peak = audio.Read();
                    Check(peak >= 0 && peak <= 1, "System audio meter initializes and returns a valid peak");
                }
                context.Detach();
                Native.GetWindowRect(game.Handle, out var restored);
                Check(Native.GetWindowLongPtr(game.Handle, Native.Style) == style && restored.Rectangle == initial.Rectangle, "Detaching restores original game styles and bounds");
                using (var positioned = new FrameContext(test: true, initialSettings: savedPlacement))
                {
                    game.Activate();
                    positioned.Attach(game.Handle);
                    positioned.UpdateFrame();
                    Native.GetWindowRect(game.Handle, out var placed);
                    var expectedPlacement = Layout.Place(Screen.PrimaryScreen!.Bounds, new Size(1920, 1080), new Point(37, 91));
                    Check(placed.Rectangle == expectedPlacement, "Game uses the configured monitor and off-center position");
                    savedPlacement.OffsetX = 500;
                    Native.SetWindowPos(game.Handle, 0, expectedPlacement.X + 50, expectedPlacement.Y + 30, expectedPlacement.Width, expectedPlacement.Height, Native.NoActivate | Native.NoZOrder);
                    positioned.UpdateFrame();
                    Native.GetWindowRect(game.Handle, out placed);
                    Check(placed.Rectangle == expectedPlacement, "Active match position is frozen and game move attempts are corrected");
                    positioned.Detach();
                }
                context.Attach(game.Handle);
                game.Close();
                // Disable discovery of the real game during this lifecycle check.
                context.UpdateFrame();
                Check(!context.Frame.Visible, "Destroyed game window cannot leave a visible frame");
                Environment.ExitCode = 0;
            }
            catch (Exception ex) { results.Add("FAIL: " + ex); Environment.ExitCode = 1; }
            finally
            {
                File.WriteAllText(Path.Combine(output, "results.json"), JsonSerializer.Serialize(results, new JsonSerializerOptions { WriteIndented = true }));
                host.Close();
            }
        };
        Application.Run(host);
    }
}
