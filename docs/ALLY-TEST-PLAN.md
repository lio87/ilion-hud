# On-device test plan (ROG Ally X)

Run in order. Stop at the first failure and send back the row number: each step tests one
thing the desktop cannot test.

## 1. It installs

1. Certificate in **Trusted People**, then double-click the `.msix`. Expect a normal
   install, no "this app package is not signed" error.
2. Settings → Apps: **ILION HUD** is listed. It has **no Start menu entry** (by design).

## 2. Game Bar sees it

3. Start a game (Steam or Xbox app, anything with a real exe).
4. Open Game Bar in Xbox full screen mode. **ILION HUD** is in the widgets list.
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
