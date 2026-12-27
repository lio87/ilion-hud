# Design

## Decided

**Tabbed pages** (Lyes, 27 Dec 2026: "Tabs and make sure controller friendly").
Four tabs, one job each:

| Tab | Holds |
|---|---|
| Upscale | upscaler choice |
| Frame gen | frame generation on/off, input, output, nvngx replacement, HUD fix, HUD limit, frame limit |
| Overlay | overlay menu, FPS counter, sharpness |
| Verify | verify results, then Install / Undo / Open log / Refresh |

**Controller first.** The widget is built for the Ally X's sticks and buttons, not for a
mouse:

| Input | Does |
|---|---|
| D-pad up / down | move between rows, scrolls the focused row into view |
| D-pad left / right | change the focused row's value (cycles a list, steps a number) |
| A | select: toggle, cycle, or run the action |
| B | cancel a pending confirm, otherwise close the overlay |
| X | refresh (re-read the game) |
| Y | verify and repair |
| LB / RB | previous / next tab |

Rows are focus targets, not buttons inside rows: one focus ring, one row per control, so
nothing can be half-focused. Read-only rows (verify results) are skipped by the D-pad.

**Destructive actions need two presses.** Install and Undo ask for a second A inside 8
seconds instead of opening a dialog, because dialogs are the worst thing to navigate with
a D-pad.

**Size.** Default 440x640, resizable 380..700 wide and 480..900 tall, matching the FSR4Lite
widget's footprint on the same screen.

## Still open

- Whether the header should show live FPS. That needs a value the host does not have yet.
- Whether to add a second "pinned" mini-widget that shows one line of status only.
- Which settings belong on which tab once Lyes has used it; the mapping is one method
  (`PanelFor` in `MainPage.xaml.cs`) so it is cheap to change.
- Whether Install should offer the optional mods (XeMFG, DLSS Enabler, MFG Unlocker) or
  stay engine-plus-base. Today it is engine plus base only.
