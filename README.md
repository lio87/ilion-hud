# ILION HUD

A private Xbox Game Bar widget for the ASUS ROG Ally X that installs, verifies and
controls [OptiScaler ILION](https://github.com/ENE4S/ILION-Setup) per game without
leaving Xbox full screen mode.

> **Status: source only.** Nothing in this repository has been compiled or run yet.
> The Game Bar widget is a UWP XAML app and can only be built on Windows with the
> Windows SDK and the UWP workload, so the first build and every on-device test
> happen on the Ally X. See `docs/BUILD.md` and `docs/ALLY-TEST-PLAN.md`.

## What it is

| Part | Project | What it does |
|---|---|---|
| Widget | `src/IlionHud.Widget` | The UI inside Game Bar. UWP XAML, controller-first, pinned or overlay. |
| Host | `src/IlionHud.Host` | Full-trust companion process. Detects the running game, reads and writes `OptiScaler.ini`, drives `Setup.Core` for install / verify / rollback. |
| Contract | `src/IlionHud.Contract` | The command names and keys both sides use. |

Game Bar only renders a widget while the overlay is open, so this is a
**control surface**, not a persistent always-on HUD. The always-on variant is a
different piece of work inside ILION's own ImGui menu.

## How install and control work

1. The widget declares `microsoft.gameBarUIExtension` in its manifest, which is what
   puts it in the Game Bar widgets list.
2. A full-trust process (`Host\IlionHud.Host.exe`) ships inside the same MSIX and is
   started on demand with `FullTrustProcessLauncher`.
3. The host connects back to the widget over a `windows.appService` named
   `com.ilionhud.bridge`. The widget sends commands, the host does the file work and
   answers.
4. Installing means calling `SetupEngine.NewInstallAsync` from ILION-Setup's own
   `Setup.Core`, so hashing, backups and rollback stay ILION's code, not a copy.

## Build

See `docs/BUILD.md`. Short version, on Windows:

```powershell
git submodule update --init --recursive
.\build\build.ps1 -Configuration Release -Sign
```

## Layout and design decisions still open

See `docs/DESIGN.md`. The widget layout (tabbed pages vs one scrolling page) is
still being decided with Lyes; the code is written so switching costs one file.
