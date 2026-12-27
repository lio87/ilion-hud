# Limits and what is not proven

## Built, not yet run

The MSIX compiles, packs and signs in CI. Nothing has been installed on the Ally X and no
screen in this repository has come from the real widget. Treat every claim below as
"written and compiled", not "working".

## Not the same thing as an Xbox HUD

Xbox mode exposes no third-party HUD or overlay API. This is a Game Bar **widget**: it draws
only while the overlay is open. There is no always-on strip over the game. The always-on
version would have to be drawn inside the game process, which means forking ILION's own
ImGui menu.

## Unconfirmed until tested on the Ally

- **D-pad behaviour inside a widget.** Whether Game Bar hands `GamepadA` / `GamepadDPad*` to
  the widget as key events, or swallows some of them, is untested. The key map is one method
  (`OnKeyDown`) and easy to change.
- **Pivot with a controller.** The tab strip may take focus itself. If it does, the tabs
  move to a custom row.
- **Temperature, watts and battery.** The mockups show them. The host does not read any
  sensor yet, and whether a packaged app can read them on the Ally X is unverified. Until
  then the HUD does not claim those numbers.
- **First install from inside the overlay.** The install runs in the host, not the widget, so
  closing the overlay should not kill it, but that is exactly what step 6 of the test plan
  checks.

## Refused on purpose

- Game Pass / Microsoft Store games in `WindowsApps`: the folder is protected. The HUD
  refuses instead of forcing it. ILION Setup on the desktop is the only route there, and it
  has the same limit.
- Games with EasyAntiCheat, BattlEye or GameGuard next to the exe: refused, because writing
  OptiScaler into those is how accounts get banned.
- Online games generally: the HUD says "single player only" and means it.

## Choices that will need revisiting

- **Install is engine plus base only.** No optional mods (XeMFG, DLSS Enabler, MFG
  Unlocker). ILION Setup on the desktop still owns those.
- **Rollback takes the newest completed operation.** `OperationEngine.CanRestore` was not
  used because its return convention could not be confirmed from the source without running
  it; `Restore` is called inside a try/catch instead, and a refusal is reported as a message.
- **Progress during install is coarse.** `NewInstallAsync` takes an `IProgress<T>` whose
  record type lives in Setup.Core but was not located while writing this, so the host passes
  null and reports start and finish only.
- **The host ships self-contained.** That adds roughly 70 MB to the MSIX and removes the
  "install the .NET 10 runtime first" failure mode on a handheld.

## Licence

GPLv3, because the host links `Setup.Core` from ENE4S/ILION-Setup. No code from the FSR4Lite
widget is used; that package has no licence, so none of it was copied or decompiled.
