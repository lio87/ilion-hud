# On-device test plan (ROG Ally X)

## 0. Installing (two clicks, and a fallback if Windows asks)

The release carries the package, the certificate, and the three UWP framework packages it needs.

1. Download **all** the files from the release into one folder.
2. Double-click `ilionhud.cer` → **Install Certificate** → **Local Machine** → Next →
   **Place all certificates in the following store** → Browse → **Trusted People** → Next → Finish.
3. Double-click the `.msix`.
   - If Windows says it needs a framework package, install the three `.appx` files in the same
     folder first (double-click each), then the `.msix` again. On a machine with the Store these
     are usually already present, which is why this step is normally skipped.

`install.cmd` does all of it in one go when PowerShell scripts are allowed: it trusts the
certificate, installs the framework packages, then the app. It fails when AppLocker or a WDAC
policy blocks scripts, which is when the route above is the one to use.

Proven on a clean Windows image by CI (run 26): certificate trusted, framework packages installed,
package registered, host runtime and data files present.

## 1. It installs

1. Certificate in **Trusted People**, then double-click the `.msix`. Expect a normal
   install, no "this app package is not signed" error.
2. Settings → Apps: **Xbox Ally X** is listed. It has **no Start menu entry** (by design).

## 2. Game Bar sees it

3. Start a game (Steam or Xbox app, anything with a real exe).
4. Open Game Bar in Xbox full screen mode. **Xbox Ally X** is in the widgets list.
5. Open it. Expect the header to show the game name and "ILION is not installed".
   - If it says "No game found", the game's exe was not matched to a library: this is the
     `GameLocator` check, and it needs the exe path.

## 3. Controller

6. D-pad up/down moves one row at a time and the focused row scrolls into view.
7. LB/RB change tabs, and the first row of the new tab takes focus.
8. D-pad left/right changes the focused value; A also cycles it.
9. B closes the overlay. B during a pending confirm cancels instead.
10. Nothing needs the mouse or a keyboard.

## 4. Reading the game

11. With ILION already installed by ILION Setup on a game, the header shows the version and
    the loader (`dxgi.dll`).
12. Changing a value, then closing and reopening the widget, shows the new value.
13. Opening `OptiScaler.ini` in the game folder on the desktop shows the same value and the
    file's comments are still there.

## 5. Verify

14. **Y** (or the Verify row) lists files with Ok / Warn / Error and a summary.
15. Delete one base file in the game folder on purpose, run Verify again: it comes back as
    missing. Do not repair it yet.

## 6. Install from the overlay

16. Pick a game with no ILION installed. Tab to Verify → **Install ILION** → press A twice.
17. The widget says it is installing, and after a few minutes the header changes to the
    installed version. (A first install downloads the frozen base; it can take minutes.)
18. The game now has `dxgi.dll` and `OptiScaler.ini`, and ILION's menu opens in game with
    the hotkey.
19. Run **Verify**: every file Ok.

## 7. Refusals

20. Point the HUD at a Game Pass game in `WindowsApps`: Install is refused with the
    protected-folder message, not an error code.
21. A game with EasyAntiCheat or BattlEye next to the exe: Install is refused and names the
    marker.

## 8. Undo

22. **Undo last change** on a game ILION Setup wrote to: the files go back to what they
    were, and the widget says what was undone.

## 9. Things to report back

- Does Game Bar keep the widget open while the game is running, or does it drop the
  connection when the overlay closes?
- How long does the first install take, and does the widget survive it?
- Does the Pivot header row take the D-pad, or fight it?
- Any row that is unreachable, or that loses focus after a change.

## 10. Tonight's build (2026-12-27): the one button and the log

23. Setup tab → **XAX Mode** → A, then A again inside 8 seconds. Expect a message with a key
    count, "Restart the game to apply it", and the name of the copy it kept of the old
    `OptiScaler.ini` (`OptiScaler.ini.bak-YYYYMMDD-HHMMSS`). If a game already had OptiScaler
    before ILION, the Setup tab says so in a row above.
24. Open the game's `OptiScaler.ini` on the desktop: `Fsr4ForceModel=auto`,
    `Fsr4SrVariant=4.1.2l-lossy`, `InterpolationCount=2`, `DynamicMFG=true`,
    `FramerateTargetDMFG=60`, `FramerateLimit=60` are all there, and the file's comments
    survived. `Fsr4Preset` must be exactly what it was before the press: the button never
    changes the preset, because that is the render resolution.
25. Press it a second time: it should say "Already the Z1E setup" and change nothing.
26. In game: frame gen on, 60 cap holding, and the picture the same resolution as before.
27. Setup tab → **Save current settings as a profile**, then change a value, then press the
    profile row and confirm: the value comes back.
28. Setup tab → **Save log bundle**: a zip appears on the Desktop with a `session-*.jsonl` in it.
29. Header shows `Deck: Verified` / `Playable` / `Unsupported` for a Steam game (first open may
    need one refresh, X, because the rating is fetched in the background).
30. A game outside any launcher (a portable or repacked copy): start it, open the widget, and
    the header should name it instead of saying "No game found" - but only if its folder
    already carries ILION or the HUD has seen that exe before.

Report back: the key count from step 23, whether frame gen held 60 at 17 W, and the zip from
step 28.
