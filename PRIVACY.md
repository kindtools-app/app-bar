# Kindtools App Bar – Privacy Policy

Last updated: 31 December 2026

Kindtools App Bar is a Windows utility by Kindtools. It does not collect, store or send any personal data.
There are no accounts, no ads, no analytics and no telemetry.

## What stays on your computer

- **Settings** (the programs, folders and files on the bar with their names, icons and launch options, the bar's look
  and behaviour, theme, language) are saved in a `settings.json` file. Items are stored under their path (for example
  `C:\Program Files\…\app.exe` or a folder path). If you choose a monitor for the bar, its Windows identifier is saved too.
  A copy of the last good settings is kept next to the file (`settings.json.bak`).
- **Exported bar** (`.appbar`): created only when you click *Export…*, in the place you choose. It contains the items on
  your bar with their paths, so look at it before you share it. *Import…* saves your current bar as
  `before-import.appbar` next to the settings.
- **A log file** (`appbar.log`) with technical messages, used only to diagnose problems. It may contain the names and
  paths of the items on your bar. It is never sent anywhere.

Where the files are kept:

- portable version (a `Data` folder next to `AppBar.exe`, as in the portable zip): that folder;
- otherwise: settings in `%APPDATA%\AppBar`, the log in `%LOCALAPPDATA%\AppBar` (Microsoft Store version: the app's
  own data folder managed by Windows).

**Start with Windows**, when you turn it on, adds a value in
`HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run` (Microsoft Store version: a startup task you can
also manage in Task Manager → Startup apps).

To show and start your items, the app asks Windows for their names and icons and starts them the same way as a
double-click in File Explorer. When you click a folder on the bar, it reads the names, dates and
icons of what is inside and shows them as a list; the list is not saved or sent anywhere. It does not read the contents
of your files.

## The only internet connection: update check

The version downloaded from GitHub (exe and portable zip) checks for a newer version **once a day**. It sends one
anonymous request to the GitHub API (`api.github.com/repos/kindtools-app/app-bar/releases/latest`) and reads the
version number of the latest release. The request contains nothing about you or your programs; like any web request,
GitHub sees your IP address and the app's name and version (for example `AppBar/1.0.0`). GitHub's handling of this is
described in the
[GitHub Privacy Statement](https://docs.github.com/site-policy/privacy-policies/github-general-privacy-statement).

If a newer version exists, the app shows a notice. Nothing is downloaded or installed until you click **Install and
restart**. Then the app downloads the new exe and its checksum file (`SHA256SUMS.txt`) from the app's own release on
GitHub, again as anonymous requests, checks that the exe is exactly the published file (SHA-256) before replacing
itself, and restarts. You can also download the new version yourself from the release page.

You can turn the check off in **Settings → General → Check for updates automatically**. The Microsoft Store version
does not check at all: the Store updates it.

## Links

Links in the app (Ko-fi, GitHub, the Kindtools website) open in your web browser. What those sites collect is covered
by their own privacy policies.

## Children

The app collects no data from anyone, including children.

## Changes and contact

Changes to this policy are published with new versions of the app and on GitHub. Questions:
<https://github.com/kindtools-app/app-bar/issues>.
