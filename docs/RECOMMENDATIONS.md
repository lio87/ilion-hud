# What works best for this game on the Z1E, and how the HUD knows

The Setup tab answers three different questions. They have three different sources, and the
HUD keeps them apart on screen instead of blending them into one confident number.

| Question | Source | Shown as |
|---|---|---|
| What does ILION support for this game on this chip? | ILION's signed catalog + GPU table | chip `ILION` |
| What does Lyes want on this handheld? | his own stated target | chip `YOUR Z1E` |
| What actually ran here last time? | a profile the HUD recorded on the device | chip `MEASURED` |
| Nothing is known | - | chip `NO DATA`, and no recommendation |

## 1. ILION's own verdict, per game and per chip

`SetupEngine.Resolve(arch, api, ilionVersion)` already exists and already answers this. For
every catalog entry it returns `Compatible`, `Warning`, `Incompatible` or `Informative`, a
reason, and whether ILION itself would preselect it. The HUD calls it and shows the result; it
does not have its own opinion about mods.

The chip matters, and the mapping is not the obvious one. `Gpu.Classify` sends anything
matching `RADEON...\d{3,4}M`, `Z1` or `AMD CUSTOM GPU` to **`amd_apu`** - "APU / bajo consumo,
Radeon 780M / Z1 / Steam Deck" - not to `rdna3`. Two consequences the HUD states plainly:

- Entries whose `para` is `["rdna3","rdna4"]` (d4r, NoExcuse-FG, openrr, nr-mochizuki,
  dlssnr) come back **incompatible** on the Ally, because ILION says they are for discrete
  cards. The HUD shows "Not for APU" with the catalog as the reason.
- Entries marked `recomendado: ["rdna3"]` (XeMFG XMX, HelixSR) do **not** preselect on
  `amd_apu`. So the HUD does not claim ILION recommends them here, even though it recommends
  them for desktop RDNA 3.

That second point is the one to be careful with: it would be easy, and wrong, to read
`recomendado` as "recommended for Z1E". It is not.

## 2. The Z1E target

His stated target (2026-12-20): keep it at **17 W or lower**, **capped at 60 fps**, and use
whatever frame-generation multiplier keeps it snappy rather than a fixed x2. That is a rule
about the *ini*, not about mods, and it is what the `YOUR Z1E` chip means:

| Row | Value | Why |
|---|---|---|
| Upscaler | `ffx` (FSR 4 path) | ILION's own default for a capable AMD GPU, and what his current games use |
| Frame gen output | `fsrfg` | runs on the shader cores, which is all the Z1E has |
| HUD fix | `true`, limit `1` | the UI has to stay out of generated frames or it doubles |
| Frame rate cap | `60` | his cap, so frame gen has a target to fill |

This rule is a **proposal the HUD shows before it writes anything**. It is not yet proven on
his device, and the exact key combination that gives "dynamic x2/x3 at 17 W" needs one game
where he confirms the result. Until then the row says so and "Apply recommended" is a single
confirmed write of four ini values.

## 3. Measured profiles: the only thing that can be called "best for this game"

Everything above is compatibility and intent. None of it knows whether a given game runs
better at 45 fps with x3 or 60 with x2. That needs a measurement, so:

- After a game has been played with a setup that he is happy with, **Save as this game's
  profile** writes `%LOCALAPPDATA%\IlionHud\profiles\<game id>.json`: the four ini values, the
  installed mods with versions, the engine version, and when it was recorded.
- From then on, the Setup tab for that game verifies against *that* profile instead of the
  generic rule, and the rows carry the `MEASURED` chip with the date.
- Verification is `SetupEngine.Verify` (file hashes against the frozen base) plus the ini
  comparison plus `ModInstaller.Installed` for each mod. Nothing new is invented: the same
  checks ILION Setup runs, compared against a target the HUD holds.

So "best for this game" becomes a fact the device recorded, not a claim the widget makes.

## 4. What the HUD will not say

- It will not call anything "best" without either ILION's catalog or a measured profile
  behind it. No chip, no recommendation.
- It will not carry a per-game settings list from the internet in v1. If that is ever added
  (rogallylife and similar), each row has to name its source and be marked third-party, and
  it must never overwrite a measured profile.
- It will not install a mod ILION marks incompatible for `amd_apu`, and it will not silently
  drop one either: it shows which ones are excluded and offers "Install without it".

## 5. What changes in the code

Small, because the hard parts already exist:

1. `IlionBackend`: a `Setup()` command that returns `Resolve(arch, api, ilion)` grouped into
   compatible / warning / incompatible, plus `Verify`, plus the stored profile if there is
   one. The `Why` strings come back in Spanish from Setup.Core, so they go through
   `VerifyText` like the verify messages already do.
2. `IlionBackend`: `SaveProfile` and `ApplyRecommended`, the latter writing only the four ini
   values through the same preserving editor.
3. `MainPage`: the Verify tab becomes the Setup tab - verdict card, recommended rows with
   chips, checks, actions. `PanelFor` already maps rows to tabs, so the layout work is one
   method plus the new card.

## 6. The renders

`docs/screens/hud-tab0-setup-*.png`, 440x640 at 2x, the real widget size:

- **ready** - everything in place, 12 of 12 checks.
- **differs** - two ini values off, with the exact keys named and "Apply recommended".
- **apu** - two picked mods that ILION says are not for this chip, and what the HUD does
  instead of installing them.
