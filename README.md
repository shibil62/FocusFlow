# FocusFlow

A native Windows productivity app that brings your calendar, tasks, and focus timer together in one place.

**Built with C# and WPF**, FocusFlow is designed for a fast, native Windows experience — no browser engine, Java runtime, or background server required.

## Features

- **Dashboard** — Overview of your tasks and upcoming deadlines.
- **Calendar** — Day, week, month, and agenda views, with drag-to-create and drag-to-move support.
- **Task management** — Tasks, subtasks, and recurring tasks.
- **Power Mode** — Focus timer for distraction-free work sessions.
- **Analytics** — Track your productivity and progress.
- **Desktop widget** — Keep important information accessible.
- **Tray reminders** — Get reminders directly from the Windows system tray.
- **Themes** — Light and dark colour themes.
- **Backup and export** — Back up your data and export it as CSV or JSON.

All data is stored locally on your computer in `%APPDATA%\FocusFlow`.

## Keyboard Shortcuts

| Shortcut | Action |
|---|---|
| `Ctrl + N` | New task |
| `Ctrl + K` | Search |
| `Ctrl + T` | Go to today |
| `Ctrl + D` | Toggle light/dark mode (Classic theme) |
| `Ctrl + B` | Toggle sidebar |
| `Ctrl + 1–7` | Switch pages |
| `Ctrl + ,` | Settings |
| `Ctrl + Z` | Undo |
| `F1` | Help |

## Download

Download the latest version from **[GitHub Releases](https://github.com/shibil62/FocusFlow/releases)**.

Available builds:
- **FocusFlow.exe** — Portable Windows executable.
- **MSI Installer** — Standard Windows installation package.

**Requirements:** Windows 10 (version 1809 or newer), 64-bit.

No additional runtime installation is required.

## Build from Source

### Requirements

- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- [WiX Toolset v3.14](https://github.com/wixtoolset/wix3/releases) — required only for building the MSI installer.

### Build

Run the following command from the project root:

```cmd
build.cmd
```

Build outputs are placed in the `dist` directory.

### Run During Development

```cmd
dotnet run --project src\FocusFlow.App
```

Debug builds use `%APPDATA%\FocusFlow-Dev`, keeping development data separate from your normal FocusFlow data.

## Project Structure

```text
FocusFlow/
├── .github/
│   └── workflows/
├── installer/
├── src/
│   ├── FocusFlow.App/
│   └── FocusFlow.Core/
├── FocusFlow.sln
├── build.cmd
├── README.md
└── LICENSE
```

- **FocusFlow.App** — The WPF user interface.
- **FocusFlow.Core** — Core application logic, data handling, services, calendar, and theme functionality.
- **installer** — MSI installer configuration.
- **.github/workflows** — GitHub Actions build and release automation.

## Releasing

Push a version tag such as `v2.0.0` to trigger the GitHub Actions release workflow. The workflow builds the Windows executable and MSI installer and attaches the generated files to the release.

## Data & Privacy

FocusFlow stores application data locally on your Windows computer. It does not require an account, cloud synchronisation, or a background server.

## Licence

Released under the [MIT License](LICENSE).
