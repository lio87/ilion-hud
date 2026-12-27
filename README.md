# Xbox Ally X (XAX)

A Game Bar widget for the ROG Ally X that sets up and controls **ILION** (a fork of OptiScaler)
inside a game, from the controller, without a keyboard.

![Concept design: the widget's Setup tab and the keys one press writes](docs/screens/concept-design.png)

*Concept design. The left side is the widget's Setup tab, drawn with the wording the code uses
today; the right side is the exact set of keys XAX Mode writes into a game's `OptiScaler.ini`.
This is a drawing, not a screenshot: nothing has run on an Ally yet, and when it does, a real
capture replaces this picture.*

## What it does

- **XAX Mode**, one press: writes the low-wattage Z1E set into the game's `OptiScaler.ini`
  (FSR 4 with the frame generation the engine supports, a 60 target, frame gen allowed to switch
  itself off, cap 60, latency on auto), installs **MFG-Unlocker** through ILION's own engine, and
  installs **FSR 4 Lite Lossy** from its author's release, then selects it. It never changes the
  game's resolution or its upscaler preset.
- **Profiles** per game. A new profile starts from the active one.
- **Setup tab** with the state of the game: which FSR 4 build is loaded, what the OptiScaler wiki
  lists for this game, whether an older OptiScaler is in the folder, and what Windows recorded the
  last time it crashed.
- **Backups**: before anything writes to a game, the OptiScaler that was already there is copied
  (loader, config, `OptiScaler` folder) with a SHA-256 per file, and a restore that checks those
  hashes before writing anything back. `OptiScaler.ini` gets a copy before every write.
- **Log bundle**: one JSON line a second (CPU, memory, GPU load, VRAM, game, profile), zipped to
  the Desktop on request.
- **Restart the game** so a new setup loads without leaving Game Bar.
- **Update tab**: checks GitHub for a newer build when the widget opens, and installs it (never
  while a game is running).

## Install

1. Download **all** the files from the newest release into one folder.
2. Double-click `ilionhud.cer` → **Install Certificate** → **Local Machine** → Next →
   **Place all certificates in the following store** → Browse → **Trusted People** → Next → Finish.
3. Double-click the `.msix`. If Windows says a framework is missing, install the three `.appx`
   files in the same folder first, then the `.msix` again.

Or right-click `install.cmd` → **Run as administrator**, which does steps 2 and 3 for you. If your
machine blocks scripts, the three steps above still work by hand.

Then: start a game, open Game Bar, open **Xbox Ally X**. On a game without ILION, the Verify tab
installs it; on a game with it, XAX Mode is one press.

## Status, honestly

- Compiles, packages and installs on a clean Windows image (CI runs those steps on every build),
  and the unit tests cover the ini writer, the profiles, the exe-name matching, the backup and
  restore, the crash report parser and the wiki notes.
- **Nothing has been run on an Ally yet.** The widget appearing in Game Bar, the ILION install
  inside a game, the Unlocker and Lite Lossy downloads, the restart row, the GPU counters and the
  Deck rating are all untested on the device.
- **Offline games only.** ILION and OptiScaler modify files inside the game, and anti-cheat
  systems can ban an account for that. Installing ILION is refused outright in a folder with an
  anti-cheat marker (EasyAntiCheat, BattlEye, GameGuard, `start_protected_game.exe`), and XAX Mode
  there skips the Unlocker and Lite Lossy and says so. That check is a file-name heuristic, not a
  promise: a game can be online-only without shipping those files.
- The log has no FPS, frame times or chip power yet; it says so in every row rather than writing a
  zero. Those need ADLX and a frame-time source.

## Credits and licences

XAX is a front end. The work that makes games faster is other people's, and this project would not
exist without it:

| Component | Author | Licence | How it is used |
|---|---|---|---|
| [ILION](https://github.com/ENE4S/Optiscaler-ILION) and [ILION-Setup](https://github.com/ENE4S/ILION-Setup) | ENE4S | GPL-3.0 | the engine inside the game, and the install engine this widget links as a library |
| [OptiScaler](https://github.com/optiscaler/OptiScaler) | OptiScaler team | GPL-3.0 | the upscaler and frame generation ILION is built on |
| [MFG-Unlocker](https://github.com/dashdogy/MFG-Unlocker) | dashdogy | MIT, with an Intel-derived shader notice | installed through ILION's catalog mod, not bundled here |
| [fsr4-shader-performance-overrides](https://github.com/zgauthier2000/fsr4-shader-performance-overrides) | zgauthier2000 | GPL-2.0 | FSR 4 Lite Lossy, downloaded from its author's release at your request, never bundled |
| [XeSS SDK](https://github.com/intel/xess) | Intel | Intel licence | `libxess_fg.dll` and `libxell.dll`, fetched by ILION's engine as its own dependencies |
| Microsoft UWP framework packages | Microsoft | redistributable app framework | published with each release so a clean machine can install the app |

XAX itself is **GPL-3.0** (see `LICENSE`), because it links ILION-Setup's Setup.Core, which is
GPL-3.0. `NOTICE.md` lists what is bundled and what is fetched.

The per-game notes in `src/IlionHud.Host/data/game-notes.json` are facts taken from the OptiScaler
wiki (status, inputs, which kind of problem is listed) with the page as the source. The wiki's text
is not copied.

## Build

See `docs/BUILD.md`. The short version: `build/build.ps1 -Configuration Release -Sign` on Windows
with the Windows SDK and the UWP workload, after `git submodule update --init --recursive`.
