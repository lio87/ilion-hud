# How it fits together

```
Xbox Game Bar (Xbox full screen mode)
  |
  |  renders the widget's XAML into the overlay
  v
IlionHud.Widget  (UWP app, app container, no file access)
  |   declares  microsoft.gameBarUIExtension   -> shows up in the widgets list
  |   owns      windows.appService com.ilionhud.bridge
  |
  |  ValueSet request / response, JSON in "json"
  v
IlionHud.Host    (full-trust process inside the same MSIX, Host\IlionHud.Host.exe)
  |   started on demand with FullTrustProcessLauncher("Widget")
  |   connects back to the app service as a client
  |
  +--> Setup.Core (from ENE4S/ILION-Setup, linked as a library)
  |      SetupEngine.NewInstallAsync  -> download, hash, stage, back up, write
  |      SetupEngine.Verify           -> per-file state against the frozen base
  |      OperationEngine.All/Restore  -> undo what Setup did
  |
  +--> OptiScaler.ini  (read and written in the game's own folder)
  +--> %LOCALAPPDATA%\IlionHud        (state, logs, Setup's staging and backups)
```

## Why two processes

A UWP app in the app container cannot write into a game folder, and Game Bar only renders
UWP XAML. The full-trust companion is Microsoft's documented answer to that: the package
declares `windows.fullTrustProcess` with `rescap:runFullTrust`, and the widget launches it
by parameter group. Everything that touches a file happens there.

## Why Setup.Core and not a copy

Installing ILION means downloading the frozen OptiScaler base, verifying each file by
SHA-256, staging, backing up what is replaced, and writing an operation log that can be
undone. ILION-Setup already does all of it and is the thing the game files are already
managed by. Linking its `Setup.Core` keeps one implementation, and keeps rollback working
across both entry points. It also makes this repository GPLv3.

## The settings are not hardcoded values

`settings.schema.json` lists the rows the HUD can offer: section, key, kind and allowed
values, all taken from the published `OptiScaler.ini`. Before a row is shown, the host
checks that the section and key exist in *this game's* ini. So the HUD can never invent a
key, and a row simply disappears if a future OptiScaler drops it. Values are written with
an editor that preserves comments, ordering and inline notes, and never rewrites a line it
did not change.

## Nothing is written blind

- WindowsApps / protected folders are refused, not forced.
- A folder that cannot be written is refused before anything else happens.
- Anti-cheat markers next to the game exe stop the install and say so.
- Install and undo ask for confirmation in the UI.
- Every write goes through Setup.Core's backup and operation log.
