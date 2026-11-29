# League Frame

A Windows tray utility that surrounds a positioned 1920×1080 League game with black or animated surroundings. The launcher is ignored. The frame hides when you switch to another application, returns when you return to the game, and disappears when the game window closes. The tray utility keeps waiting for the next match.

## Start

For a friend: send **`release/LeagueFrame-1.0.0-win-x64.zip`**, or just the `LeagueFrame.exe` inside it. The ZIP includes a short `QUICKSTART.txt`. It is a standalone Windows x64 build; your friend needs no .NET SDK/runtime, GitHub account, or Tailscale connection. Personal settings and logs are not included.

1. Run `release/portable/LeagueFrame.exe`. This standalone build includes the .NET runtime and needs no installer. The smaller build from `./build.ps1` goes into `release/LeagueFrame` and requires the .NET 10 Windows Desktop Runtime.
2. In League **during a game**, select **Video → Windowed** and **1920×1080**. Keep your monitor at its native 4K resolution.
3. Before a game, double-click the tray icon to position the game area and save. The utility detects `League of Legends.exe`, removes the window decorations, and locks its client area to your saved position. The 1920×1080 size is in physical pixels, regardless of Windows scaling. On a smaller screen it clamps to the screen size.
4. Alt+Tab to Spotify or any other app: the frame disappears. Alt+Tab back to League: it returns. The frame has no separate taskbar or Alt+Tab entry and does not take keyboard focus.

Right-click the League Frame icon in the system tray (possibly inside the hidden-icons arrow). Select **Preview** to test the behavior without League; close the preview with Alt+F4. **Exit** stops the background utility and restores the game window if it is still running. **Enable automatic framing** can also be unchecked to restore the original window.

**Start with Windows** is optional and off by default. It saves a per-user Run entry pointing to the current executable. Keep that executable in a stable location; toggle the setting again after moving it. No administrator privileges are requested.

## Position setup

Double-click the tray icon, or choose **Set game position…** from its menu. Opening the executable again also brings up setup. Select your monitor, drag the blue game rectangle to the position you want, and click **Save position**. You can also enter exact pixel distances from the monitor's left and top edges.

The saved monitor and position apply when the next game opens. Position editing is locked while a League game process exists, including when you Alt+Tab away. The game stays at its saved position throughout the match, and setup unlocks when the game closes. If you have never saved a position, the previous centered placement is used. Positions are clamped to fit if your display changes; unplugging the selected display moves the game onto an available monitor.

The setup preview is scaled to fit its window; the game keeps its actual configured pixel size. **Center** resets the preview to the middle. Closing setup without saving leaves your saved position unchanged. `--setup` opens the same editor when launching from a shortcut.

## Effects

- **Pure black**: default; no continuous repainting while active.
- **Slow aurora**: softly animated blue/purple surroundings at up to 20 fps.
- **Audio-reactive aurora**: brightness follows the Windows default multimedia playback device's peak level. This includes music, game audio, and other system sounds; it is not a Spotify-only or beat detection integration. No microphone or recording is used. Device changes are picked up within five seconds.
- **Champion health**: teal/green when healthy, red below 30% health. Reads the documented local Live Client Data API once per second while the game is focused. Falls back to healthy colors if the API is unavailable. Preview uses the healthy fallback.

Only the game monitor is covered. The hole is an actual excluded window region, so the utility does not render over the game or intercept its mouse input. Clicking the surrounding frame does nothing. It does not capture the mouse; League's own windowed mouse behavior still applies.

The utility uses ordinary external Win32 window operations; it does not inject code, read game memory, install drivers, or modify League configuration files. Compatibility with League/Vanguard must still be checked on your installation; no Riot approval is claimed. Exclusive fullscreen is not supported; select Windowed first. Native window operations can be blocked if the game runs at a higher privilege level. Prefer running both normally.

## Settings and troubleshooting

Settings are saved in `%LOCALAPPDATA%\LeagueFrame\settings.json`. Width and height can be edited there while the utility is closed; defaults are 1920 and 1080. Errors are written to `errors.log` in the same folder. Invalid settings fall back to defaults.

The app restores the original window borders and position when disabled or exited normally. Force-killing the utility cannot run cleanup; if that happens, close/reopen the game to restore its window decoration. The topmost frame belongs to the utility's process, so Windows removes it when that process terminates.

Optional command-line switches: `--demo` opens the preview and exits when it closes; `--effect=Black|Aurora|Audio|Health` chooses an effect for that session; `--diagnostics` writes local window state to `diagnostics.json` in the settings folder for troubleshooting. `LeagueFrame.exe --quit` gracefully stops an existing instance and restores the game window.

## Build and verify

Requires Windows and .NET 10 SDK. No NuGet dependencies.

```powershell
dotnet build -c Release
# Standalone, versioned ZIP for sharing:
./build-release.ps1
./build.ps1
# Optional standalone build, including the .NET runtime:
./build.ps1 -Portable
# Real Win32 window lifecycle/focus tests plus effect render checks:
Start-Process ./bin/Release/net10.0-windows/LeagueFrame.exe -ArgumentList '--self-test' -Wait
# Activate the temporary "League Frame integration checks" window if it opens in the background.
Get-Content ./bin/Release/net10.0-windows/test-results/results.json
```

The tests create temporary windows and exercise focus loss/return, minimize/restore, game closure, physical pixel sizing, region exclusion, and restoration of window styles/bounds. They briefly change focus. They do not test a real League process, exclusive fullscreen, Vanguard, or every multi-monitor/DPI combination. Check a Practice Tool match before relying on it in a live match.

GitHub Actions builds the standalone ZIP on pushes to `main`. Pushing a version tag such as `v1.0.1` creates a GitHub Release with the ZIP and its SHA-256 checksum. Generated binaries stay out of Git history.

Implementation references: [Win32 window positioning](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setwindowpos), [foreground event hooks](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setwineventhook), [Windows audio peak meter](https://learn.microsoft.com/en-us/windows/win32/api/endpointvolume/nn-endpointvolume-iaudiometerinformation), [Riot Live Client Data API](https://developer.riotgames.com/docs/lol#game-client-api_live-client-data-api).
