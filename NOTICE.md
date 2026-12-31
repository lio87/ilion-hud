# Notices

Xbox Ally X (XAX) is a front end. The software that makes games faster is other people's work.
This file says what is in the repository, what is fetched at run time, and under what terms.

## In this repository

**XAX itself is licensed GPL-3.0.** The full text is in `LICENSE`.

It is GPL-3.0 because the host process (`src/IlionHud.Host`) links `Setup.Core` from
[ENE4S/ILION-Setup](https://github.com/ENE4S/ILION-Setup) as a library, and that project is
GPL-3.0. The combined work therefore carries the same terms. ILION-Setup is pulled in as a git
submodule under `third_party/ILION-Setup` and keeps its own licence and copyright.

Nothing from the FSR4Lite widget (ROG Ally Life) is used. That package ships no licence, so none of
it was copied, decompiled or reused. The Game Bar packaging pattern comes from Microsoft's public
Game Bar SDK documentation and its MIT-licensed XboxGameBarSamples, and from the SDK's own NuGet
package.

The per-game notes in `src/IlionHud.Host/data/game-notes.json` record facts from the
[OptiScaler wiki](https://github.com/optiscaler/OptiScaler/wiki) - the status of a game, its
inputs, which kind of problem is listed - with the wiki page as the source. Wiki prose is not
copied into this repository.

## Fetched at run time, never bundled

These are downloaded by the widget or by ILION's own engine, at your request, from their authors'
releases. They are not part of this repository or its releases.

| Component | Author | Licence | What it is |
|---|---|---|---|
| [ILION](https://github.com/ENE4S/Optiscaler-ILION) | ENE4S | GPL-3.0 | the upscaler engine that runs inside the game; installed by ILION-Setup's engine |
| [OptiScaler](https://github.com/optiscaler/OptiScaler) | the OptiScaler team | GPL-3.0 | the upscaler and frame generation. ILION's engine installs it, and the OptiScaler-direct path installs the author's nightly package itself, checked against a pinned SHA-256 (package and every file placed). Its `Licenses\` folder is carried into `OptiScaler\Licenses\` in the game folder |
| [MFG-Unlocker](https://github.com/dashdogy/MFG-Unlocker) | dashdogy | MIT, with an Intel-derived shader notice | frame generation multiplier. Through ILION's catalog mods, or as `OptiScaler\plugins\MFGUnlocker.asi` on the direct path, checked against the author's `SHA256SUMS.txt` |
| [fsr4-shader-performance-overrides](https://github.com/zgauthier2000/fsr4-shader-performance-overrides) | zgauthier2000 | GPL-2.0 | FSR 4 "Lite Lossy", downloaded from the author's release and checked against a pinned SHA-256 before it is placed: `ILION\FSR_Versions\4.1.2l-lossy` on ILION's path, `OptiScaler\amd_fidelityfx_upscaler_dx12.dll` on the direct path, with OptiScaler's own copy kept as `.optiscaler` |
| [XeSS SDK](https://github.com/intel/xess) | Intel | Intel licence | `libxess_fg.dll` and `libxell.dll`. On ILION's path its engine fetches them; on the direct path they arrive inside the OptiScaler package under `Licenses\XeSS_LICENSE.txt` |

If you redistribute a build of XAX, the GPL-3.0 terms apply to it, and the components above keep
their own authors' terms.

## Microsoft

The widget is a UWP app packaged for Game Bar. The releases include Microsoft's redistributable
framework packages (`Microsoft.NET.CoreRuntime.2.2`, `Microsoft.NET.CoreFramework.Debug.2.2`,
`Microsoft.VCLibs.140.00`) so a clean Windows machine can install it. Those packages are
Microsoft's, redistributed unmodified under their own terms.

## Trademarks

ROG Ally and ASUS are trademarks of ASUSTeK Computer Inc. Xbox, Game Bar and Windows are
trademarks of Microsoft Corporation. AMD, Radeon and FidelityFX are trademarks of Advanced Micro
Devices, Inc. Intel and XeSS are trademarks of Intel Corporation. This project is not affiliated
with, endorsed by or supported by any of them.
