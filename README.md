# Ledge

<p align="center">
  <img src="assets/icon.png" alt="Ledge icon" width="128" height="128"/>
</p>

<p align="center">
  <strong>Sticky notes that live on the edge of your screen.</strong>
</p>

<p align="center">
  <a href="https://github.com/chuakhaiyi/Ledge/releases/latest/download/Ledge-Setup.exe">
    <img src="https://img.shields.io/badge/Download-Latest%20Release-blue?style=for-the-badge" alt="Download"/>
  </a>
  <a href="https://github.com/chuakhaiyi/Ledge/releases">
    <img src="https://img.shields.io/github/v/release/chuakhaiyi/Ledge?style=for-the-badge" alt="Latest Release"/>
  </a>
  <a href="https://dotnet.microsoft.com/en-us/download/dotnet/10.0">
    <img src="https://img.shields.io/badge/.NET-10.0-purple?style=for-the-badge" alt=".NET 10.0"/>
  </a>
</p>

---

## Features

| Feature | Description |
|---------|-------------|
| **Edge Dock** | Notes live as a compact stack at the screen edge (left or right). 20px collapsed, expands on hover. |
| **Hover to Peek** | Hover near the edge → word preview. Hover a specific tab → full note preview. |
| **Click to Open** | Click any tab → opens as a draggable, resizable floating window. |
| **Keyboard Driven** | `Ctrl+Alt+N` new note, `Ctrl+Alt+A` all notes, `Ctrl+Alt+D` focus dock, `Ctrl+.` cycle color, `Esc` close. |
| **8 Colors** | Butter, Clay, Moss, Sky, Blush, Slate, Sand, Ink — muted, paper-like tones. |
| **Pin & Archive** | Pin important notes (always visible, copper dot). Archive to hide without deleting. |
| **10-Second Undo** | Delete a note? You have 10 seconds to undo via toast notification or `Ctrl+Z`. |
| **Light/Dark Mode** | Follows Windows theme automatically, or force Light/Dark in settings. |
| **Private by Design** | No accounts, no cloud, no telemetry, no update checks. Your notes never leave your PC. The only network calls are the Ledge Pro licence checks (licence key and PC name only). |
| **Fullscreen Aware** | Dock auto-hides during games/fullscreen apps, reappears when you return. |
| **Windows Installer** | Per-user installation, Start Menu shortcut, optional startup, and uninstall. No .NET runtime required. |

---

## Ledge Pro

Ledge is free. A one-time **Ledge Pro** upgrade adds:

| Pro feature | What it does |
|-------------|--------------|
| **Daily backups** | A copy of your notes every day, last 30 days kept. Settings → Pro → *Restore from a backup*. |
| **Version history** | Right-click a note → *Version history…* to see and restore earlier text. A version is kept each time you return to a note after a short break. |
| **Reminders** | Right-click a note → *Remind me…*. The note pops up at that time (or the next time Ledge starts, if the PC was off). |
| **Tags** | Right-click a note → *Tags…*. Filter All Notes by tag, or search `#tag`. |
| **Password-locked notes** | Right-click a note → *Lock with password…*. The text is encrypted (AES-256-GCM, key from PBKDF2-SHA256). **A forgotten password cannot be recovered.** Pictures and attached files are not encrypted. |
| **Custom colours & themes** | Any note colour, picked by eye (*Custom colour…* in the colour palette), the Midnight and Paper themes, and a Custom theme you design yourself (Settings → Appearance). |
| **Portable mode** | Keep notes next to `Ledge.exe` on a USB stick. Free for anyone who already used it before Pro. |

**Buying and activating:** buy from the link in Settings → Pro, then paste the licence key from the email into *Enter licence key*. Ledge checks the key once online and then works offline; it re-checks about once a week when online, and a refunded key turns Pro off. *Remove Pro from this PC* frees the key for another PC. If Pro ends, nothing is lost: locked notes still open with their passwords and existing tags, reminders and colours stay.

---

## Images and editing

Paste a screenshot with **Ctrl+V**, or use **Insert image** in the note toolbar for a PNG/JPEG. Images sit inline with text and fit the note width. Click an image to see its original size; right-click to resize or remove it. Image deletion supports Undo.

Paste a web address, or finish typing one with Space/Enter, to make it a blue, underlined link. Click to open it in your browser. Right-click to rename its display text, copy the address, or remove the link while keeping the text. Only HTTP/HTTPS web addresses are opened as links.

Use the always-visible **paperclip** button to attach a file, then click its name to open it in the default Windows app. Right-click to change its display name or remove it from the note. Files are copied into the `attachments` folder beside `store.json`, so moving the original does not break a note. Back up this folder along with `images` and `store.json`. Removing an attachment retains its copy for undo and backups; automatic orphan cleanup is not included. Search indexes display names, not attachment contents. Older Ledge releases cannot preserve these new content types when editing notes.

Appearance settings control the note font and size. Lists starting with `-`, `*`, `�`, or a number continue on Enter; Tab/Shift+Tab adjust indentation and Enter on an empty list item ends the list.

Images are copied into the `images` folder beside `store.json`; keep that folder when backing up or moving your notes. The store saves ordered text/image references alongside plain text, so old text notes remain readable. Search and text exports use text only (no OCR). PNG/JPEG imports are limited to 25 MB and 40 megapixels. Image files are retained after removal to protect undo and backups; automatic orphan cleanup is not included yet. Older Ledge releases do not preserve image attachments when editing a note.

## Quick Start

1. **Download and run** `Ledge-Setup.exe` from [Releases](https://github.com/chuakhaiyi/Ledge/releases/latest).
2. **Install** for your Windows account, then open Ledge from the Start Menu. Optional startup and desktop shortcuts are offered during setup. The installer is currently unsigned.
3. **Use it**:
   - `Ctrl+Alt+N` → New note
   - `Ctrl+Alt+A` → Open library (all notes)
   - `Ctrl+Alt+D` → Focus dock (keyboard navigate with ↑↓, Enter to open, Esc to close)
   - Hover right screen edge → peek your notes

---

## Screenshots

> *Screenshots coming soon — the app is functional and ready to use!*

### Dock (collapsed)
*The 20px copper accent bar at the screen edge*

### Dock (peeked)
*Hover → tabs slide out with word previews*

### Note Window
*Draggable, resizable, 8 colors, pinned indicator*

### Library Window
*Search, sort, pin, archive, export — all notes in one place*

---

## Settings

Double-click the tray icon to open All Notes. Settings shares this window; individual notes remain separate floating windows. Uninstalling Ledge retains notes and settings in `%APPDATA%\Ledge`.

| Tab | Options |
|-----|---------|
| **General** | Start with Windows, Portable mode, Dock edge (Left/Right/Top) |
| **Appearance** | Theme (System/Light/Dark; Pro: Midnight with a starry sky, Paper with a paper texture, and Custom to design your own), Show dock only on hover |
| **Hotkeys** | Rebind all 4 hotkeys (shows "Taken" if conflict) |
| **Pro** | Licence status, buy/activate/remove Pro, backups (restore, open folder) |
| **Advanced** | Open data folder, Reset to defaults |

---

## Data Storage

| Mode | Location |
|------|----------|
| **Default** | `%APPDATA%\Ledge\store.json` + `settings.json` |
| **Portable** | Next to `Ledge.exe` (entire folder is self-contained) |

- **Format**: JSON, human-readable, no database
- **Backup**: `store.json.bak` kept as one-step safety net; Pro adds daily copies in `backups\` (30 days) and per-note versions in `history\`
- **Atomic writes**: Temp file → rename, never corrupts on crash
- **Portable**: Copy the folder anywhere, runs on any Windows 10/11 PC

---

## Building from Source

### Prerequisites
- [.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)
- Windows 10/11 (for WPF)
- Release packaging: Inno Setup 6.

### Build
```powershell
git clone https://github.com/chuakhaiyi/Ledge.git
cd ledge
dotnet build Ledge.sln --configuration Release
```

### Build the installer
Before the first release, create the Ledge Pro product in Dodo Payments (with licence keys turned on) and put its product ID (`pdt_...`) in `src/Ledge.Core/Services/ProLicense.cs` (`ProductId`); the buy link is made from it. The build refuses to package a release while `ProductId` is empty, because any Dodo Payments key would then unlock Pro. For a local test build only, add `-AllowUnconfiguredPro`.
```powershell
dotnet test Ledge.sln -c Release
.\build\installer.ps1
```
Output: `artifacts/installer/Ledge-Setup.exe` and its SHA256 checksum. The installer installs to `%LOCALAPPDATA%\Ledge` without administrator rights.

### Publish only (development / portable use)
```powershell
.\build\publish.ps1 -OutputDir artifacts/app
```
Output: `artifacts/installer/Ledge-Portable-win-x64.zip`. The install-free ZIP uses the usual AppData note store by default.

---

## Architecture

```
Ledge/
├── src/
│   ├── Ledge.Core/       # Domain logic, models, persistence
│   ├── Ledge.App/        # WPF UI, windows, controls, services
│   └── Ledge.Native/     # Win32 P/Invoke (hotkeys, window styles)
├── tests/
├── build/
│   ├── publish.ps1       # Portable build script
│   ├── installer.ps1     # Installer build script
│   └── Ledge.iss         # Inno Setup definition
├── assets/
│   └── icon.ico
├── .github/workflows/    # CI/CD
└── Ledge.sln
```

**Tech Stack**: WPF on .NET 10, C#, Win32 P/Invoke, JSON persistence

---

## Why Ledge?

| Problem | Ledge's Answer |
|---------|----------------|
| "I need a quick note but don't want to open an app" | `Ctrl+Alt+N` → type → `Esc` |
| "My taskbar is cluttered with Notepad windows" | No taskbar entry, no Alt+Tab entry |
| "I accidentally close notes and lose them" | 10-second undo on every delete |
| "I don't want my notes in the cloud" | 100% local; the only network call is the Pro licence check |
| "Dark mode flashes white when I open notes" | Follows system theme instantly |
| "I want to carry my notes on a USB" | Portable mode — copy folder, run anywhere |

---

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md) for guidelines.

1. Fork the repo
2. Create a feature branch
3. Make your changes
4. Run `dotnet build` and verify
5. Submit a PR

---

## License

Copyright © 2026 Ledge. All rights reserved. Ledge is proprietary software: you may not copy, modify, redistribute or resell it without written permission.

---

## Acknowledgments

- Inspired by [Peeky Notes](https://www.peekynotes.in/) and [Hold My Notes](https://holdmynotes.app/)
- Fonts: [Fraunces](https://fonts.google.com/specimen/Fraunces) (OFL) & [General Sans](https://www.fontshare.com/fonts/general-sans) (Fontshare Free)
- WPF, .NET, and the Windows API

---

<p align="center">
  <strong>Ledge — Notes that sit on the edge, not in your way.</strong>
</p>
