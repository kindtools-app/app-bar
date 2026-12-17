# Kindtools App Bar

A free Windows 10/11 app: **your favourite programs and folders in a glass bar that slides down from the top edge of the screen**. Move the mouse to the top of the screen and the bar appears; move away and it hides. Smoked-glass look, colourful tiles taken from the icons and a smooth magnifying wave under the cursor. Small and quiet: about 22 MB of RAM and 0 % CPU while idle.

Free, no ads, no tracking. By [Kindtools](https://kindtools-app.github.io) · [Support on Ko-fi](https://ko-fi.com/kindtools) · [Report a problem](https://github.com/kindtools-app/app-bar/issues)

## Features

- **Slides down from the top edge.** Move the mouse to the top edge of the screen (above the bar's centre) and the bar slides down; move lower and it hides again. It stays hidden in full-screen games and videos.
- **Magnifying wave.** Icons grow under the cursor and their neighbours make room, at your monitor's full refresh rate.
- **Programs, folders and files.** Click an icon to start the program (always a new window) or open the folder.
- **Add by drag and drop.** Drag a program, shortcut, folder, file or an app from the Start menu onto the bar.
- **Reorder by drag and drop.** Drag an icon along the bar; the others move aside. Dropping outside the bar or pressing Esc changes nothing.
- **Edit an item** (right-click → *Edit…*): name, custom icon, arguments, *run as administrator*. Also *Add separator* and *Remove*.
- **Tiles** (right-click → *Add tile*): play / pause, next and previous track, mute sound, mute microphone, and the other Kindtools apps installed on this PC. A muted tile turns red. Nothing is added on its own.
- **Settings** (right-click on the bar or the tray icon → *Settings…*): magnification, wave range, show and hide delays, glass opacity and tint (Windows accent or one of 12 colours), full-screen behaviour; start with Windows, automatic update check, theme (system / light / dark) and language. Changes apply at once, and the bar stays open while the Settings window is active so you can see the effect. *Restore defaults* resets only the sliders.
- **Tray icon** with *Settings…*, *About* and *Exit*.
- **Languages:** English, Polish, German, French, Spanish and Italian. The Windows display language is used by default.
- **About window:** version and edition, update check, Ko-fi, license and privacy policy (both readable offline).
- **Where settings live** (`settings.json` with your bar items, and the log `appbar.log`):
  - portable: the `Data` folder next to `AppBar.exe` (the portable zip includes it);
  - otherwise: settings in `%APPDATA%\AppBar`, the log in `%LOCALAPPDATA%\AppBar`;
  - Microsoft Store version: the app's own data folder managed by Windows.
- **Update check** (exe / portable only): once a day a short separate process (`AppBar.exe --check-updates`) sends one anonymous request to the GitHub releases API. A newer version shows a notice; nothing is downloaded until you click **Install and restart** in the About window, which downloads the release's exe, checks its SHA-256 against `SHA256SUMS.txt`, replaces the exe and restarts the bar. Turn it off in Settings. The Store version doesn't check, the Store updates it. Details: [PRIVACY.md](PRIVACY.md).
- Only one copy runs at a time.

Works on Windows 10 (1809+) and Windows 11, x64.

## Install / run

- **Microsoft Store**: [Get it from Microsoft Store](https://apps.microsoft.com/detail/9P6XR07KZ25N).
- **Portable zip** from [GitHub Releases](https://github.com/kindtools-app/app-bar/releases): unzip the `App Bar` folder anywhere (also a USB stick); settings stay in its `Data` folder. Windows SmartScreen may warn on first start because the exe isn't code-signed: *More info → Run anyway*. Compare the file with `SHA256SUMS.txt` from the release; anyone can verify a download with `gh attestation verify AppBar.exe --repo kindtools-app/app-bar`.
- Or just the exe: `AppBar.exe` is self-contained (no .NET installation needed).

**Start with Windows** (Settings → General) writes a value in `HKCU\…\Run`; the Store version uses a Windows startup task instead (Task Manager → Startup apps).

To remove the app: turn off *Start with Windows*, exit it from the tray menu, and delete the exe with its `Data` folder (or `%APPDATA%\AppBar` and `%LOCALAPPDATA%\AppBar`). The Store version uninstalls like any Store app.

### Command-line options

| Option | Meaning |
|---|---|
| `--pinned` | Keep the bar open (testing). |
| `--warp` | Software rendering instead of the graphics card. |
| `--debug-fps` | Log frames per second, state changes and a summary of every animation. |
| `--memory-report` | After a minute, write a memory breakdown to the log. |
| `--settings <file>` | Use another settings file. |
| `--settings-window` | Open the Settings window (with `--edit <id>`: edit an item, with `--about`: the About window). |
| `--theme light\|dark` | Force the window theme (screenshots, tests). |
| `--check-updates` | One update check (started by the bar). |

## Build

Requires the .NET 10 SDK (x64) on Windows.

```powershell
git submodule update --init   # shared Kindtools code in external\kindtools-common
dotnet build AppBar.slnx -c Release
dotnet test AppBar.slnx
./publish.ps1                 # tests + dist\<version>\: exe, portable zip, MSIX, SHA256SUMS.txt
```

`AppBar.exe` is one file: the Settings, Edit and About windows are the same exe started with `--settings-window` (WPF is loaded only in that process, so the bar itself stays small). A running bar locks its files: exit it before building.

Texts live in `tools\strings\strings_table.py` (all six languages side by side); see `tools\strings\README.md` to regenerate the `.resx` files.

### Project layout

| Project | What it contains |
|---|---|
| `src/AppBar.Core` | Logic without Windows APIs: layout, the magnifying wave, animations, edge trigger, settings, data location, localized strings. Covered by the tests. |
| `src/AppBar.App` | Win32 + DirectComposition + Direct2D: the window, drawing, the mouse hook (with a watchdog that installs it again if Windows removes it), shell items, tray icon, update check. |
| `src/AppBar.Settings` | Settings, Edit and About windows (WPF, a library inside the same exe). |
| `packaging/` | MSIX manifest (startup task `AppBarStartup`), `store-identity.json` (filled from Partner Center), Store listing texts. |
| `tests/AppBar.Tests` | xUnit tests. |
| `tools/` | `strings` (translations), `make-icon.py`, `measure-memory.ps1`. |

## Releasing

1. Bump `<Version>` in `Directory.Build.props` (`publish.ps1` refuses to overwrite an existing `dist\<version>`).
2. `./publish.ps1` → `dist\<version>\`.
3. **GitHub** (`kindtools-app/app-bar`): push the commit, then the tag: `git tag v<version>; git push origin v<version>`. The *Release* workflow builds `AppBar.exe` and `KindtoolsAppBar-<version>-portable.zip` on GitHub, attests their origin and creates a **draft** release with them and `SHA256SUMS.txt`; check it and press *Publish release*. The update check reads the latest non-prerelease release's tag; "Install and restart" needs `AppBar.exe` and `SHA256SUMS.txt` attached under exactly these names.
4. **Microsoft Store:** fill `packaging\store-identity.json` with the values from Partner Center → Product identity, run `publish.ps1` again, and upload `KindtoolsAppBar-<version>.msix`. Listing texts: `packaging\store-listing.md`. Privacy policy URL for the listing: the published PRIVACY.md.
   - Local test of the package: turn on Developer Mode, unzip the .msix (it's a zip) and run `Add-AppxPackage -Register <folder>\AppxManifest.xml`; or sign it with a test certificate.

## License

Source code: [PolyForm Strict 1.0.0](LICENSE), with an additional permission to use official builds for any purpose, including at work. Redistribution is not allowed; please link to the official downloads.
