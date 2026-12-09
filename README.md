# FocusFlow

A native Windows app that puts your calendar, tasks and a focus timer in one place. Built with C# and WPF: no browser engine, no Java, no background server.

**Features:** dashboard with deadline intelligence, calendar (day / week / month / agenda, drag to create and move), tasks with subtasks and recurrence, Power Mode focus timer, analytics, a desktop widget, tray reminders, colour themes with light and dark, backup and export (CSV / JSON). Everything is stored locally in `%APPDATA%\FocusFlow`.

**Shortcuts:** Ctrl+N new task, Ctrl+K search, Ctrl+T today, Ctrl+D light/dark (Classic theme), Ctrl+B sidebar, Ctrl+1..7 pages, Ctrl+, settings, Ctrl+Z undo, F1 help.

## Download
Get `FocusFlow.exe` (portable) or the `.msi` installer from the Releases page. Windows 10 (1809) or newer, 64-bit. Nothing else to install.

## Build from source
Requires the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0). For the MSI, also [WiX Toolset v3.14](https://github.com/wixtoolset/wix3/releases).

```
build.cmd
```
Output: `dist\FocusFlow.exe` and `dist\FocusFlow-1.0.0-x64.msi`. To change the version, edit `Version` in `src/FocusFlow.App/FocusFlow.App.csproj` and `VER` in `installer/build-msi.cmd`.

Run during development: `dotnet run --project src\FocusFlow.App` (Debug builds use `%APPDATA%\FocusFlow-Dev`, never your real data).

## Releasing on GitHub
Push a tag such as `v1.0.0`; the workflow in `.github/workflows` builds the exe and MSI and attaches them to a release.

## Layout
`src/FocusFlow.Core` holds the logic (data, services, calendar and theme maths). `src/FocusFlow.App` holds the WPF interface. `installer/` holds the MSI definition.

## Licence
MIT, see `LICENSE`.
