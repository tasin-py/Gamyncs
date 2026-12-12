<p align="center">
  <img src="docs/images/banner.svg" alt="Gamyncs: your game saves, on every PC you play on" width="100%">
</p>

<p align="center">
  <a href="https://github.com/tasin-py/Gamyncs/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/tasin-py/Gamyncs?color=0A5BD8&label=release"></a>
  <a href="https://github.com/tasin-py/Gamyncs/releases"><img alt="Downloads" src="https://img.shields.io/github/downloads/tasin-py/Gamyncs/total?color=0A5BD8&amp;cacheSeconds=3600"></a>
  <a href="LICENSE"><img alt="MIT License" src="https://img.shields.io/github/license/tasin-py/Gamyncs?color=2CA02C"></a>
  <img alt="Windows 10 and 11" src="https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-0078D6?logo=windows&logoColor=white">
  <img alt=".NET 10" src="https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white">
  <img alt="C#" src="https://img.shields.io/github/languages/top/tasin-py/Gamyncs?color=239120">
  <img alt="Installer size" src="https://img.shields.io/badge/installer-2.2%20MB-0A5BD8">
  <img alt="Google Drive" src="https://img.shields.io/badge/sync-Google%20Drive-4285F4?logo=googledrive&logoColor=white">
  <br>
  <a href="https://github.com/tasin-py/Gamyncs/commits"><img alt="Last commit" src="https://img.shields.io/github/last-commit/tasin-py/Gamyncs?color=6B7280"></a>
  <img alt="Code size" src="https://img.shields.io/github/languages/code-size/tasin-py/Gamyncs?color=6B7280">
  <a href="https://github.com/tasin-py/Gamyncs/issues"><img alt="Issues" src="https://img.shields.io/github/issues/tasin-py/Gamyncs?color=6B7280"></a>
  <a href="https://github.com/tasin-py/Gamyncs/stargazers"><img alt="Stars" src="https://badgen.net/github/stars/tasin-py/Gamyncs?color=F5B301&amp;icon=github"></a>
  <a href="https://github.com/tasin-py/Gamyncs/network/members"><img alt="Forks" src="https://badgen.net/github/forks/tasin-py/Gamyncs?color=6B7280&amp;icon=github"></a>
  <a href="https://www.supportkori.com/tasinpy"><img alt="Buy Me a Coffee" src="https://img.shields.io/badge/Buy%20Me%20a%20Coffee-support-FFDD00?logo=buymeacoffee&logoColor=black"></a>
</p>

**Gamyncs** is a small Windows game launcher that keeps your save files in sync between your PCs, using your own Google Drive. Play on your desktop, carry on from the same save on your laptop. Before every game it shows your saves from all your PCs, picks the newest one, and starts the game. When you quit, it stores a new autosave and syncs it.

It's lightweight. The installer is 2.2 MB and needs no admin rights. While a game is running Gamyncs uses no CPU at all; it just waits for the game to close.

## Contents

- [Features](#features)
- [Screenshots](#screenshots)
- [Install](#install)
- [How to use it](#how-to-use-it)
- [Your Google Drive and privacy](#your-google-drive-and-privacy)
- [Resource use](#resource-use)
- [Build from source](#build-from-source)
- [Changelog](#changelog)
- [Credits and support](#credits-and-support)
- [License](#license)

## Features

- **One-click play with save sync.** Pick a game, and Gamyncs pulls in the newest save from your other PCs, starts the game, and makes an autosave when you quit.
- **Save picker with an auto-start countdown.** Before playing, a short list shows every save (this PC and your other PCs) with its date, device and size. The newest is selected and starts by itself after 8 seconds. Click anything to stop the countdown and choose another. You can change the time or turn the picker off in Settings.
- **7 autosaves and 7 manual slots per game.** Autosaves roll (the oldest one goes); manual slots are kept until you replace them. Name your saves ("Before the final mission"), load, rename, delete, or copy an autosave into a manual slot.
- **Conflict safety.** If you played on two PCs without syncing, the picker opens and waits for you to choose, with no countdown. Before any save is loaded, the current files are backed up as a safety copy.
- **Finds the save folder for you.** It uses a built-in list of known games, Steam's folders, and common save locations. *Find by playing* watches which folder changes while you play.
- **Works with launcher stubs.** If a game's exe only starts another launcher and quits, Gamyncs waits for the real game to finish.
- **Per-game folders in Drive.** Each game gets its own folder, with readable file names like `Autosave 2026-11-27 18.30 (Gaming PC).zip`.
- **New PC, same library.** Sign in on another PC and your games appear. The first time you double-click one, Gamyncs asks where it's installed there, so it never guesses and starts the wrong program.
- **Shortcuts.** Desktop and Start menu shortcuts for each game, with the game's own icon, run the sync-and-play flow without opening the main window.
- **Tray and startup.** Starts with Windows and closing the window keeps it in the tray (both on by default, both can be turned off). In the tray it only retries uploads that failed, for example while you were offline.
- **Your name on saves.** Choose the name shown next to every save you make from this PC.
- **Played without Gamyncs? Press Sync.** If you started a game from Steam or its own icon, *Sync now* (or *Refresh*) saves the new progress as an autosave and uploads it.
- **Offline works.** Without a connection, saves stay on the PC and upload later.
- **Themes.** Classic XP blue, Minimal light, Minimal dark, Pitch black and Midnight blue. Pick one in Settings and it changes straight away.
- **Your library, your way.** Show games as a list, tiles, icons with names, or icons only (hover an icon for its details), in four sizes. Sort by name, last played or last synced, or drag games into your own order.
- **Quick actions.** Select a game and Play, Edit, Delete and Refresh appear on the toolbar. Click empty space or press Esc to deselect.
- **Paths at a glance.** In Details, hover the game or save path to see the full location; double-click to open it.
- **One-click updates** from Settings or the About window.

## Screenshots

<p align="center">
  <img src="docs/images/01-main.png" alt="Gamyncs main window with a game library and task pane" width="760"><br>
  <sub>The library. Select a game for Play, Edit, Delete and Refresh. Games from your other PCs show "Not set up on this PC" until you double-click and choose their exe.</sub>
</p>

<p align="center">
  <img src="docs/images/02-picker.png" alt="Save picker with the newest autosave selected and an 8 second countdown on Play" width="620"><br>
  <sub>The save picker: the newest save is selected and starts in 8 seconds.</sub>
</p>

<table>
  <tr>
    <td align="center"><img src="docs/images/08-dark.png" alt="Gamyncs in the Minimal dark theme" width="420"><br><sub>Minimal dark theme (four more in Settings)</sub></td>
    <td align="center"><img src="docs/images/09-icons-tooltip.png" alt="Icons only view with the game's details shown on hover" width="420"><br><sub>Icons only: hover a game for its details</sub></td>
  </tr>
  <tr>
    <td colspan="2" align="center"><img src="docs/images/10-list.png" alt="List view sorted by last played" width="560"><br><sub>List view, sorted by last played. Drag games to arrange them yourself.</sub></td>
  </tr>
  <tr>
    <td align="center"><img src="docs/images/03-autosaves.png" alt="Autosaves window" width="420"><br><sub>7 rolling autosaves, with a Refresh button</sub></td>
    <td align="center"><img src="docs/images/07-manual.png" alt="Manual saves window" width="420"><br><sub>7 manual slots, named the way you like</sub></td>
  </tr>
  <tr>
    <td align="center"><img src="docs/images/04-settings.png" alt="Settings window" width="340"><br><sub>Settings: theme, your name on saves, startup, tray, countdown, updates</sub></td>
    <td align="center"><img src="docs/images/05-about.png" alt="About window with update check and Buy Me a Coffee" width="380"><br><sub>About: one-click updates and Buy Me a Coffee</sub></td>
  </tr>
  <tr>
    <td colspan="2" align="center"><img src="docs/images/06-locate.png" alt="Prompt asking where a game is installed on this PC" width="330"><br><sub>On a new PC, double-clicking a game asks where it's installed</sub></td>
  </tr>
</table>

## Install

1. Download **`Gamyncs-Setup-1.1.4.exe`** from the [latest release](https://github.com/tasin-py/Gamyncs/releases/latest).
2. Run it. It installs for your Windows user only, so it doesn't ask for admin rights. You can choose the folder.
3. If the .NET 10 Desktop Runtime isn't installed, the installer downloads and installs it for you (about 55 MB, once).
4. On the last page, choose whether to launch Gamyncs, add a desktop shortcut and open this page. All three are ticked by default.

Prefer no installer? Download **`Gamyncs-1.1.4-portable.zip`**, unzip it anywhere and run `Gamyncs.exe`. You need the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0).

**Requirements:** Windows 10 or 11 (64-bit), and a Google account for syncing.

**Uninstall** from *Settings → Apps* (or *Add or remove programs*). It removes the game shortcuts and the startup entry, and asks whether to delete your local save copies too (it doesn't by default). Your Google Drive is left untouched.

## How to use it

1. **Add a game.** Click *Add game* and choose the game's `.exe`. Gamyncs suggests a name, the icon and the save folder; use *Find automatically*, *Find by playing* or *Browse* if it needs help.
2. **Sign in with Google** (left pane, or *Sync now*). Your browser opens; pick your account and allow access. Gamyncs notices on its own when you're done.
3. **Play.** Double-click the game (or use its desktop shortcut). The save picker opens with the newest save selected and starts it after 8 seconds. When you quit the game, a new autosave is made and synced.
4. **On your other PC,** install Gamyncs and sign in with the same Google account. Your games show up. Double-click one, choose where it's installed on that PC, and play.

Tips:

- **Autosaves / Manual saves** (toolbar) show every stored save. *Refresh* (or F5) saves any new progress of the selected game and fetches its latest saves from Google Drive. *Sync now* does that for every game.
- Right-click a game for its menu: change icon, shortcuts, open the save folder, edit or remove.
- **Sort** and **View** (top right) change the order and the layout. Drag a game to put it where you want; the order is remembered. Ctrl + mouse wheel changes the size of the games.
- Keys: **Esc** deselects, **Delete** removes the selected game, **F5** refreshes, **Enter** plays.
- *Settings* has the theme, your name on saves, Start with Windows, Close to tray, the save picker and its countdown.
- To quit completely, right-click the tray icon and choose **Exit**.

## Your Google Drive and privacy

- Gamyncs uses Google's **`drive.file`** permission. It can only see files **it created**; it can't read, change or delete anything else in your Drive.
- Everything goes into one **Gamyncs** folder, with a subfolder per game (`saves.json`, `icon.png` and the save `.zip` files). The game list is `Gamyncs/library.json`.
- Removing a game "everywhere" moves its folder to the Drive trash, where you can restore it for 30 days.
- Your sign-in stays on your PC, encrypted with Windows DPAPI so only your Windows user can read it. There is no Gamyncs server: your saves go straight from your PC to your own Drive.

## Resource use

Measured on Windows 11 by running Gamyncs 1.0.0 and sampling every second: main window open, then closed to the tray, then a game played from its shortcut (save picker, game running, autosave).

<p align="center">
  <img src="docs/images/resource-usage.svg" alt="Graph of Gamyncs RAM and CPU use over two minutes" width="100%">
</p>

| State | RAM | CPU |
|---|---|---|
| Main window open | about 155 MB | 0% when idle (a short spike while it opens) |
| In the tray | about 13 MB | 0% |
| While a game is running | about 45 MB (tray + the game's launcher process) | 0% (it waits on the game's process; no polling) |
| Installed size | about 0.5 MB, plus the shared .NET runtime | |

## Build from source

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and, for the installer, [Inno Setup 6](https://jrsoftware.org/isinfo.php).

```powershell
git clone https://github.com/tasin-py/Gamyncs.git
```

```powershell
cd Gamyncs
```

```powershell
dotnet publish src/Gamyncs -c Release -r win-x64 --self-contained false -p:DebugType=none -o artifacts\publish
```

```powershell
& "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe" installer\Gamyncs.iss
```

Google sign-in needs your own OAuth client ID (free, about 10 minutes). See [docs/GOOGLE_SETUP.md](docs/GOOGLE_SETUP.md). Put the downloaded file in `src/Gamyncs/google-client.json`; it's git-ignored so it never ends up in the repository.

Smoke tests: `dotnet run --project tests/Gamyncs.SmokeTest`

## Changelog

<details open>
<summary><b>v1.1.4</b> (2026-12-13)</summary>

<br>

Copy this text for the release notes:

```text
Gamyncs 1.1.4

- Found save folders now show their size next to the file count
- Each found save folder has an Open button (opens it in File Explorer) and a Copy path button
```

</details>

<details>
<summary><b>v1.1.3</b> (2026-11-28)</summary>

<br>

Copy this text for the release notes:

```text
Gamyncs 1.1.3

- Desktop and Start menu shortcuts now show the game's icon, including a custom icon you chose
- Changing a game's icon updates its shortcuts right away
- Shortcuts made with older versions get the right icon the next time Gamyncs starts
```

</details>

<details>
<summary><b>v1.1.2</b> (2026-11-28)</summary>

<br>

Copy this text for the release notes:

```text
Gamyncs 1.1.2

- The save picker now opens even when a game has only one save, so you always see which progress you start from
- New website with a privacy policy: https://tasin-py.github.io/Gamyncs/
- Google sign-in is open to everyone (no more "Access blocked" screen)
```

</details>

<details>
<summary><b>v1.1.1</b> (2026-11-27)</summary>

<br>

Copy this text for the release notes:

```text
Gamyncs 1.1.1

- Sync now and Refresh save progress from games you played outside Gamyncs (Steam, a desktop icon...) as an autosave and upload it
- That autosave is dated when the game last wrote its save, so older progress never looks newer than it is
- Refresh fetches the selected game's latest saves from Google Drive, so "Last save" under the title updates
- Game size in the View menu: small, medium, large or extra large (or Ctrl + mouse wheel)
- Renaming this PC in Settings now also renames it on the saves it made, on all your PCs
```

</details>

<details>
<summary><b>v1.1.0</b> (2026-11-27)</summary>

<br>

Copy this text for the release notes:

```text
Gamyncs 1.1.0

- Themes: Classic XP blue, Minimal light, Minimal dark, Pitch black and Midnight blue (Settings, live preview)
- Selecting a game shows Play, Edit, Delete and Refresh on the toolbar
- Click empty space or press Esc to deselect; no game is selected on start
- Sort by name, last played or last synced, or drag games into your own order
- Views: list, tiles, icons with names, icons only (hover an icon for its details)
- Details: hover the game or save path for the full location, double-click to open it
- Keys: Delete removes the selected game, F5 refreshes, Enter plays
- Thin scroll bars that follow the theme
```

</details>

<details>
<summary><b>v1.0.2</b> (2026-11-27)</summary>

<br>

Copy this text for the release notes:

```text
Gamyncs 1.0.2

- Check for Updates is now in Settings too (same one-click update as in About)
- A small loading bar shows while Gamyncs checks for updates
```

</details>

<details>
<summary><b>v1.0.1</b> (2026-11-27)</summary>

<br>

Copy this text for the release notes:

```text
Gamyncs 1.0.1

- A small loading bar now shows beside "Syncing…" and "Saving…" (main window status bar, Autosaves and Manual saves windows)
- The progress window uses the same green-block bar
- After uploading a manual save, the status says "Synced."
```

</details>

<details>
<summary><b>v1.0.0</b> (2026-11-27): first release</summary>

<br>

Copy this text for the release notes:

```text
Gamyncs 1.0.0, first release

- Game launcher that syncs save files between PCs through your own Google Drive (drive.file access only)
- Save picker before every game: the newest save is selected and starts after 8 seconds (changeable in Settings)
- 7 rolling autosaves and 7 manual slots per game, with names, load, rename, delete and copy to manual
- Refresh button (F5) in the Autosaves and Manual saves windows
- Conflict detection when you played on two PCs, plus a safety copy before any save is loaded
- Automatic save-folder detection: known games, Steam, common folders, and "Find by playing"
- A folder per game in Google Drive, with readable save file names
- Games from your other PCs are never guessed: double-click one to choose where it's installed on this PC
- Start with Windows and Close to tray, both on by default
- Your own name on saves (Settings)
- Desktop and Start menu shortcuts per game, launcher-stub support, offline mode with later upload
- One-click updates from the About window
- 2.2 MB installer: per-user, custom folder, installs .NET 10 if needed, clean uninstall
```

</details>

## Credits and support

Made by **[Tasin](https://github.com/tasin-py)**: design and development.

Save-location tips come from the community at [PCGamingWiki](https://www.pcgamingwiki.com/).

If Gamyncs saved your progress, you can buy me a coffee:

<p>
  <a href="https://www.supportkori.com/tasinpy"><img alt="Buy Me a Coffee" src="https://img.shields.io/badge/Buy%20Me%20a%20Coffee-supportkori.com%2Ftasinpy-FFDD00?style=for-the-badge&logo=buymeacoffee&logoColor=black"></a>
</p>

<img src="src/Gamyncs/Assets/buymeacoffee-qr.png" alt="QR code for Buy Me a Coffee" width="150">

## License

[MIT](LICENSE) © 2026 Tasin. Game names in the screenshots belong to their owners; Gamyncs isn't affiliated with any game publisher or with Google.
