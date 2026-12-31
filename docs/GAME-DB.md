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
| FSR 4 model | `FSR/Fsr4ForceModel` `auto`, plus `FSR/Fsr4Model` `3` where the ini documents it | `auto` / `3` | ILION's own `IdentifyGpu.cpp` sets `fsr4Support = INT8` on gfx11 (RDNA 3) by itself, so FP8 is never forced here. `Fsr4Model = 3` is INT8 **Lite**, the cheapest model that runs on this chip. The earlier claim that ILION does not read `Fsr4Model` is **withdrawn**: the base ILION pins is `optiscaler-nightly-20261009` and its ini does not document the key, while ILION 1.5.8's ini is reported to (`3` = INT8 Lite). Until the engine pin is settled (see the version note below), the host writes the key only where the game's own ini already carries it |
| FSR 4 build | `FSR/Fsr4SrVariant` | `4.1.2l-lossy`, only when that folder exists | the engine's own `FSR4Versions.h` reads `ILION\FSR_Versions\<name>\amd_fidelityfx_upscaler_dx12.dll` and the ini key names the folder |
| Preset | `FSR/Fsr4Preset` | **not written** | it sets the internal render resolution (Balanced is about 636p at 1080p out), and his rule for the button is no quality or resolution change, so the game's own preset stands |
| Frame gen | `FrameGen/Enabled` | `true` | his chain |
| FG input | `FrameGen/FGInput` | `dlssg` if the game ships DLSSG (nvngx_dlssg.dll, sl.interposer.dll or a streamline folder), else `upscaler` | the ini's own requirement for `dlssg`; the host decides this per game when the button is pressed |
| FG output | `FrameGen/FGOutput` | `xefg` | the base installs `libxess_fg.dll` and `libxell.dll` |
| Generated frames | `XeFG/InterpolationCount` | `2` (= 3X ceiling, and the lowest multiplier that can reach 60) | agreed with his x3 baseline; with dynamic MFG this is the ceiling, not a fixed multiplier. Above 2X needs an OptiScaler build that allows it (MFG Unlocker) |
| Dynamic MFG | `XeFG/DynamicMFG` | `true` | his Dec 20 "dynamic mfg"; with a ceiling set, this is what turns frame gen on and off |
| MFG target | `XeFG/FramerateTargetDMFG` | `60` | his cap |
| MFG aims at the cap | `XeFG/TargetAsCapDMFG` | `true` | dynamic MFG targets the cap itself instead of overshooting it, so nothing is generated only to be thrown away by the limiter |
| MFG rounding | `XeFG/RoundingDMFG` | `0` | rounds the multiplier down. `2` rounds up, spending power on frames above the cap |
| CPU lookahead | `Framerate/AllowedFrameAhead` | `1` | one frame: more is smoother but adds latency, the wrong trade at 17 W |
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

## From the NoExcuse-FG video (versodv v1.7.3, 31 Dec)

- XeSS MFG stays the default frame-gen provider. NoExcuse ghosts on hands and fast objects even with its
  image-quality guards, and its own author recommends XMX XeSS MFG. The widget offers NoExcuse only for
  DX11 games with no frame generation at all, where XeSS cannot hook (it gave 3x in God of War 2018),
  behind a confirm that says both that and the ghosting.
- Licence: source-available, all rights reserved, redistribution of binaries prohibited. The widget
  downloads it from github.com/versodv/noexcuse-fg and never ships it in the installer.
- Non-RDNA4 needs a one-time shader compile. The plugin's own script failed on his Ally; the standalone
  zip's install_game.bat worked and writes its cache to %LOCALAPPDATA%\RDNA3 MFG. The host reports
  whether that cache exists and does not claim success before it does. Run the .bat, never PowerShell.
- Windows Defender flags v1.7.3; the author calls it a false positive and uses 1.7.2. The row says so. The
  widget never adds an exclusion on its own.
- Open question for one A/B later: the creator claims Streamline's swapchain is much lighter than XeFG's
  own and enables OptiScaler reprojection, while adaptive mode needs the FSR swapchain. If it holds,
  XeFG through DLSSG/Streamline could be cheaper than XeFG as the FG output. Unproven on Z1E: measure
  before changing the default.
- Confirmations that match what we ship: Fsr4ForceModel auto picks INT8 Lite on APUs (standard INT8 is not
  recommended for handhelds); LatencyFlex 2 beats Anti-Lag 2 in third-person again; Allow async can crash
  and is never a default; FSR 4 and FSR-FG watermarks are proof switches like the XeFG debug view; UMA
  working range is 4-7 GB; never use the NoExcuse Launcher (a second app, against his rule).
- His baseline in that video: BIOS 343, 23 W manual, 720p, CPU boost off, FreeSync and driver VSync on,
  in-game VSync off, borderless.

## Section placement (corrected 31 Dec)

The dynamic-MFG keys are `XeFG/*`: `InterpolationCount`, `DynamicMFG`, `FramerateTargetDMFG`,
`DynamicAllow1X`, `TargetAsCapDMFG`, `RoundingDMFG`. `data/profiles.json` had four of them under
`FrameGen/*`, where OptiScaler ignores them, so the default profile ran without dynamic MFG while the
one-button path worked. Both files now use `XeFG/*`, and the profile no longer writes
`FSR/Fsr4Preset`, which would change the internal render resolution.

Engine: **OptiScaler direct, reversed by him on 31 Dec at 17:06** - "If so forget about it, use
optiscaler directly inside XAX, and link it with cybmon fsr4 lite lossy and xess mfg, like this will
guarantee all latest". That supersedes the 15:31 "Ok number 1" reading that kept ILION: the engine pin
is open again, and ILION goes. What replaces it is checked against the authors' own files, not assumed:

- **OptiScaler** `nightly-20261231`, package `OptiScaler_v10.0.1-pre1_20261231_248994c9.7z`,
  73,086,023 bytes, SHA-256 `b242b9df1a7311bacdc3f0bac102183c1e515133ce45fb84ef038be9a38427c0`.
  Listed, not guessed: it carries `OptiScaler.dll`, `OptiScaler/amd_fidelityfx_upscaler_dx12.dll`
  (57.7 MB, the file cyboman's build replaces), `libxess.dll`, `libxess_dx11.dll`, `libxess_fg.dll`,
  `libxell.dll`, the FidelityFX frame-generation and loader DLLs, `D3D12Core.dll`, Nukem's
  `dlssg_to_fsr3_amd_is_better.dll`, and a `Licenses/` folder (DirectX, FidelityFX v1 and v2, XeSS).
  It does **not** carry `fakenvapi.dll` (built in now, the `[fakenvapi]` section) or `amdxcffx64.dll`,
  which comes from his own AMD driver and is never shipped.
- **XeSS MFG (MFG Unlocker)** `v1.8.2`, `MFGUnlocker-v1.8.2.zip`, 7,198,261 bytes, placed as
  `OptiScaler/plugins/MFGUnlocker.asi`. With a nightly this recent all three of its own thresholds are
  met - nightly-20261122 for V1.8.2, 4 Nov for the plugin tabs, 21 Dec for plugins loading by default -
  so the tab that could not appear on ILION's base does appear here.
- **cyboman's FSR 4 Lite lossy** `dll-2026-11-22`, archive `fsr4.1.2-igpu-cyboman-rdna3-2026-11-22.zip`,
  which is the archive its own table names for Radeon 780M/890M (RDNA 3 and 3.5). Its folder
  `4.1.2l-lossy` supplies `amd_fidelityfx_upscaler_dx12.dll`, dropped in place of OptiScaler's own copy
  under `OptiScaler/` (OptiScaler's ini defaults `OptiDllPath=auto` to `.\OptiScaler`). Its README
  requires the game to already run FSR 4.1.1 - here OptiScaler, with `FSR/Fsr4GpuSupport = 4` and
  `FSR/Fsr4Model = 3`, the INT8 Lite path that runs on RDNA 3. The archive is a drop-in replacement for
  AMD's upscaler library and is **not** an add-on MFG Unlocker can load on its own.

ILION's base was `optiscaler/OptiScaler-nightly` at `nightly-20261009`, commit `f6f75dd`, FidelityFX SDK
v2.4.0, Streamline 2.14.1, pinned by `Manifiestos/base-congelada.json`. That base is what kept MFG
Unlocker 1.8.2's tab away: it is older than all three thresholds above. The reversal removes the pin, so
the thresholds stop mattering - and the earlier note in this document that 09 Oct satisfied 04 Nov stays
withdrawn.

Licences, checked per project: OptiScaler is GPL-3.0 and cyboman's overrides are GPL-2.0. They are
redistributed as the authors' unmodified files side by side, with their licence texts and a source
pointer; GPL-2.0 and GPL-3.0 are not merged into one combined work, and this repo's own GPL-3.0 licence
is unaffected. MFG Unlocker is MIT, and its `NOTICE.md` keeps Intel's terms for the embedded XeSS program
data plus ImGui, MinHook and Ultimate ASI Loader. The XeSS runtime arrives inside OptiScaler under
`Licenses/XeSS_LICENSE.txt`, which is also why the plugin route is preferred over XeMFG standalone: that
one needs Intel's SDK 3.0.2 files supplied separately.

Settled with him on 31 Dec, after the reversal: the default stays **FSR 4 Lite lossy** (his standing
choice; `4.1.2l-exact` becomes the option), the newest nightly is the pin, and ILION's benchmark is
rebuilt in XAX later, on top of the FPS and watt reader once his ADLX line is in. Still open, and not a
choice he has to make now: the newest nightly and the author's own `OptiScaler.dll` (`mfgunlocker-v1.8.2`,
built on nightly-20261227) cannot both be had - that build adds switching frame generation mid-game and
the Plugin FG input, at the cost of being a fixed, older commit. The pin is the nightly.

**`FSR/Fsr4GpuSupport` is written on this path, and only on this path.** The ini's own comment says
auto is "FSR4 for RDNA4, FSR3 for the rest", and this chip is not RDNA 4, so leaving it on auto is how a
game ends up on FSR 3 while the widget says FSR 4. ILION set the INT8 path from its own GPU detection
(`IdentifyGpu.cpp`, gfx11), and with no engine in between nobody does: the direct install writes
`Fsr4GpuSupport = 4` explicitly and reports it as a written key. The ILION path still writes none, and
`IniSafety` still corrects a `1` it finds to `4` on either path.

**Vulkan games take a different frame-gen route, and it is the author's own.** MFG Unlocker's OptiScaler
page says that with V1.8.2 or a current nightly, a Vulkan game on `FGOutput = XeFG` generates nothing and
shows no error; the documented route there is `FGOutput = DLSSG` with `FGNvngxReplacement = MFGUnlocker`,
so the plugin makes the frames and OptiScaler only presents them. The direct install therefore writes
`xefg` for a DirectX 12 game and switches those two keys when the detected API is Vulkan.

**What a direct install puts where** (from the package's own layout, checked file by file): `OptiScaler.dll`
renamed to the proxy name beside the game exe; `OptiScaler.ini` at the game root; `OptiScaler\` holding
the FidelityFX upscaler and frame-generation libraries, `libxess.dll`, `libxess_dx11.dll`, `libxess_fg.dll`,
`libxell.dll`, Nukem's `dlssg_to_fsr3_amd_is_better.dll` and `D3D12_OptiScaler\D3D12Core.dll`; the four
third-party licence files under `OptiScaler\Licenses\`; `MFGUnlocker.asi` under `OptiScaler\plugins\`;
and cyboman's `amd_fidelityfx_upscaler_dx12.dll` in place of OptiScaler's own, with the original kept
beside it as `.optiscaler` so the exact build is one copy away. The Vulkan libraries (73 MB) are only
placed for a game detected as Vulkan. The whole set is about 225 MB per game folder for DirectX 12.

## Crashes worth guarding against (31 Dec)

Two reports from NoExcuse-FG v1.8.0-preview.1's own notes. They are one developer's findings, not
vendor-confirmed, but the cost of being wrong is a GPU crash, so the widget guards both:

- `FSR/Fsr4GpuSupport = 1` makes OptiScaler probe the RDNA 4 native FP8 path; on RDNA 3 and RDNA 2 that
  ends in a GPU crash on Windows (their example is an RX 7800 XT). The widget never writes 1, and every
  write path now corrects an existing 1 to `4` (INT8 Lite) and logs that it did (`IniSafety`).
- Switching Anti-Lag 2 to LatencyFlex mid-game can hit a use-after-free in `AntiLag2::deinit`, because
  OptiScaler frees its `dxgi.dll` proxy object while the plugin still holds pointers into it. The latency
  rows therefore always ask for a restart: `fakenvapi` is in the restart set, so a change there is never
  applied inside a running game.

No ILION-path build writes `Fsr4GpuSupport` at all. The OptiScaler-direct path does, deliberately and with
the reason above; `IniSafety` corrects an unsafe `1` on both paths.

## Per-game capability, first slice (31 Dec)

The Frame gen tab now reports what the game folder can actually feed frame generation with, from files
that are there: DLSSG through Streamline (nvngx_dlssg.dll, sl.interposer.dll, a streamline folder), DLSS
upscaling (nvngx_dlss.dll), XeSS (libxess*.dll) and FSR (amd_fidelityfx_*). From those it names the
compatibility tier the game sits in - A with DLSSG, B with DLSS only, C with FSR or XeSS only - and says
what that tier allows.

What it deliberately does not claim: the graphics API (not read yet, so tiers D and E stay out of the
report rather than guessed) and whether the game hands over a HUD-less image (not knowable from files).
Both stay in the plan's step 2/3 work, which needs a session on the device.
