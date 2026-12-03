# DCS Shader Cache Cleaner

A small Windows tool that empties the DCS World shader caches (`fxo` and `metashaders2`) after a DCS or graphics driver update. It also tells you when that is needed.

## What it does

- **Finds Saved Games on its own** through the Windows "Saved Games" known folder, so it also works when that folder was moved. You can pick another folder with *Change…*.
- **Finds every DCS profile** in Saved Games (`DCS`, `DCS.openbeta`, `DCS.server`, …) and shows the size of each cache folder.
- **Finds the DCS version** from the registry (standalone and Steam installs), using `autoupdate.cfg`, `DCS.exe` or, as a last resort, `dcs.log`.
- **Finds the graphics driver version** through WMI. NVIDIA versions are shown the way NVIDIA writes them (e.g. `621.40`).
- **Gives advice by date:** it compares the oldest file in each cache with the time DCS was last updated (`autoupdate.cfg` / `DCS.exe`) and the time the graphics driver was installed (its Windows DriverStore folder). Caches older than the latest update need clearing; caches DCS already rebuilt after the update do not.
- **Falls back to version history:** when no dates are available, it compares the versions with those from the last time you cleared the caches (or, before the first clean, the last time it ran).
- **Clears safely:** it empties the folders and keeps the folders themselves. It refuses to run while DCS is running.

Its state is kept in `%APPDATA%\DCS Shader Cache Cleaner\state.ini`.

## Build

Needs nothing beyond Windows (it uses the .NET Framework 4.x C# compiler that ships with Windows):

```powershell
.\build.ps1
```

The result is `dist\DCS-Shader-Cache-Cleaner.exe`, a single exe with no installer.
