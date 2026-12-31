# The per-game config database

A file of per-game configurations for the Z1E, and a rule for how much each entry may claim.

## The one rule that makes this usable

Every entry carries an evidence label, and the widget prints it on the row:

| Label | Means | Who can write it |
|---|---|---|
| `TESTED` | recorded on Lyes's Ally, dated, with the game build | only a run on his device |
| `COMMUNITY` | a named third party says so, with a URL and a date | a source I can cite |
| `DERIVED` | computed from the game's own detected tech plus his standing rules | nobody; the host works it out |

Precedence is `TESTED` > `COMMUNITY` > `DERIVED`. A community entry can never overwrite a tested
one, and nothing is ever presented as tested because it looked reasonable.

There is no "best" label. "Best for this game" is only ever a `TESTED` entry; everything else
is "the recommended starting point", which is a different sentence.

## What a config is made of - all real keys, no inventions

Every field below exists in the published `OptiScaler.ini`; the comments quoted are OptiScaler's
own. The seed values come from his two statements (17 W / 60 cap / dynamic MFG on Dec 20, and
"FSR 4 Lite lossy, snappier like 1x gen, battery" on Dec 27).

| Field | Key | Value | Where it comes from |
|---|---|---|---|
| Upscaler | `Upscalers/Dx12Upscaler` | `ffx` | FSR 4 through ILION |
| FSR 4 model | `FSR/Fsr4ForceModel` | `auto` | ILION's own `IdentifyGpu.cpp` sets `fsr4Support = INT8` on gfx11 (RDNA 3) by itself; forcing FP8 on this chip is exactly what falls back to FSR 3. `Fsr4Model` and `Fsr4GpuSupport` are stock-OptiScaler keys that ILION 1.5.6 does not read |
| FSR 4 build | `FSR/Fsr4SrVariant` | `4.1.2l-lossy`, only when that folder exists | the engine's own `FSR4Versions.h` reads `ILION\FSR_Versions\<name>\amd_fidelityfx_upscaler_dx12.dll` and the ini key names the folder |
| Preset | `FSR/Fsr4Preset` | **not written** | it sets the internal render resolution (Balanced is about 636p at 1080p out), and his rule for the button is no quality or resolution change, so the game's own preset stands |
| Frame gen | `FrameGen/Enabled` | `true` | his chain |
| FG input | `FrameGen/FGInput` | `dlssg` if the game ships DLSSG (nvngx_dlssg.dll, sl.interposer.dll or a streamline folder), else `upscaler` | the ini's own requirement for `dlssg`; the host decides this per game when the button is pressed |
| FG output | `FrameGen/FGOutput` | `xefg` | the base installs `libxess_fg.dll` and `libxell.dll` |
| Generated frames | `XeFG/InterpolationCount` | `2` (= 3X ceiling) | agreed with his x3 baseline; with dynamic MFG this is the ceiling, not a fixed multiplier. Above 2X needs an OptiScaler build that allows it (MFG Unlocker) |
| Dynamic MFG | `XeFG/DynamicMFG` | `true` | his Dec 20 "dynamic mfg"; with a ceiling set, this is what turns frame gen on and off |
| MFG target | `XeFG/FramerateTargetDMFG` | `60` | his cap |
| Drop to 1X when close | `XeFG/DynamicAllow1X` | `true` | *"Lets Dynamic MFG turn frame generation off when the game alone gets close enough"* - this is the battery lever |
| Frame cap | `Framerate/FramerateLimit` | `60` | his cap |
| Latency | `fakenvapi/LowLatencyInput`, `LowLatencyOutput`, `UseFakenvapi` | `auto`, `auto`, `true` | ILION's own `ilion_info.h`: with XeFG, OptiScaler selects **XeLL** and Anti-Lag 2 is not the one in play. `auto` leaves the game's input alone and translates the output to what the setup actually uses; forcing a number would override a game's own Reflex, which is worse |
| Power | - | 17 W | **not settable here**: Armoury Crate. The database records it, the widget shows it as a reminder, and never claims to set it |

`4.1.2l-lossy` is not an ini value. It is a shader-override build that ILION ships as the
`fsr4-variantes` catalog package, so the entry records it as an **install variant**, not as a
key the HUD writes. Its own warning file is blunt: it changes the picture, and it is never for
online games or anything with anti-cheat. That warning travels with the entry.

## Online games

The database has a `multiplayer` flag. Any game flagged multiplayer, or found with an
anti-cheat marker next to its exe, gets the warning on every row and no install offered. FSR 4
Lite through OptiScaler is a modified DLL inside the game; the ban risk is real and the HUD
says so rather than burying it.

## Storage and updates

- `data/profiles.json` ships with the host: the `default` entry and any family rules
  (for example RE Engine games needing REFramework).
- `%LOCALAPPDATA%\IlionHud\profiles\<game id>.json` holds `TESTED` entries recorded on the
  device. It always wins.
- v1 has no network fetch. An update to the shipped file arrives with an app update, which
  keeps the whole thing auditable and offline. A remote file would need the same signature
  story as ILION's manifests, and that is not a thing to bolt on late.

## What it will not do

- It will not ship a list of per-game claims I cannot source. The seed has one `DERIVED`
  default and family rules with a citation; per-game `COMMUNITY` entries arrive only with a
  URL, and `TESTED` only from his own runs.
- It will not set the power profile, and it will not pretend the 17 W target is enforced.
- It will not touch a game it has flagged as multiplayer or anti-cheat protected.

## From the gamingdj4u channel study (31 Dec)

- Generated frames: the plain Intel runtime caps non-Intel XeFG at 2X, but MFG Unlocker's XeFG path runs
  2X/3X/4X on the Ally. `InterpolationCount=2` (3X) stands. On heavy titles at 17 W expect 2X in practice;
  the channel runs 23 W, so its frame rates must never be quoted as the user's expectation.
- Latency outputs are now explicit rows when the game's ini has them: XeLL (`fakenvapi/ForceXeLL`),
  LatencyFlex 2 (`fakenvapi/ForceLatencyFlex`, DX11/DX12/Vulkan) and Anti-Lag 2 (`fakenvapi/ForceAntiLag2`,
  the one in play when FG is off). All default to auto, which keeps the game's own Reflex; the default is
  pending his A/B.
- Proof switches, also rows: `FrameGen/DebugView` (pink lines from the FG path) and the driver's Anti-Lag 2
  monitor (Alt+Shift+L) which the widget can only tell him to press, since it is not an ini key.
- `FrameGen/DisableHudless` is offered for FG inputs with no HUD-less image (DLSSG through Nvngx, OptiFG as
  input): the HUD fix cannot work there and fails outright on Vulkan.
- AMDNR is out of scope for this widget entirely. He tested it on his Ally X: lagging and ghosting. Not
  behind a toggle either.
