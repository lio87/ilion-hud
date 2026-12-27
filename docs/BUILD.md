# Build and install

Nothing here has been compiled yet. This is the first thing to run, and the first
place that will need a fix; the notes at the bottom say where to look.

## What the build machine needs

- Windows 11 (or Windows 10 2004+)
- Visual Studio 2022 with the **Universal Windows Platform development** workload
- Windows 11 SDK **10.0.22621**
- .NET **10** SDK (for the host, which targets `net10.0-windows10.0.19041.0`)
- Git, with submodules

The Ally X can build it, but it needs the same toolchain; a desktop is easier.

## Steps

```powershell
git clone <this repo>
cd ilion-hud
git submodule update --init --recursive      # pulls ENE4S/ILION-Setup into third_party

.\build\make-cert.ps1                        # once: creates ilionhud.pfx + ilionhud.cer
.\build\build.ps1 -Configuration Release -Sign
```

`build.ps1` does four things:

1. `dotnet publish` the host, self-contained `win-x64`, into `src/IlionHud.Host/bin/publish`.
2. Finds MSBuild through `vswhere`.
3. Builds the widget. The widget project pulls the host publish output in as `Host\**`,
   so the full-trust exe ends up inside the MSIX.
4. Signs the `.msix` with `signtool`.

Output: `AppPackages\IlionHud_0.1.0.0_x64_...\IlionHud_...msix`.

## Install on the Ally X

```powershell
.\build\install.cmd        # elevated: trusts the cert in LocalMachine\TrustedPeople, then Add-AppxPackage
```

### Install without PowerShell

PowerShell is restricted on this Ally, so the manual route matters:

1. Copy `build\ilionhud.cer` and the `.msix` to the Ally.
2. Double-click the `.cer` → **Install Certificate** → **Local Machine** → **Place all
   certificates in the following store** → **Browse** → **Trusted People** → finish.
3. Double-click the `.msix` → **Install**.

No admin shell, no script execution policy involved.

## Where the first build will probably stop

These are the three places where a hand-written project can disagree with the real
toolchain. Each one fails loudly, with the file and element named:

1. **Manifest element order.** `Package.appxmanifest` puts `Applications`, then
   `Capabilities`, then the top-level `Extensions` (proxy/stub). If the schema wants a
   different order, the error names the element.
2. **`windows.appService` EntryPoint.** It points at the app class
   (`IlionHud.Widget.App`) because the widget uses the single-process model and handles
   `OnBackgroundActivated`. If the packer rejects it, the alternative is a class
   implementing `IBackgroundTask`.
3. **UWP workload on CI.** `.github/workflows/build.yml` assumes `windows-2022` ships the
   UWP workload. If it does not, the job fails at the widget build step, not before.

## After it installs

Open Game Bar (Armoury Crate button on the Ally X, not an Xbox button), open the widgets
list, pick **ILION HUD**. See `docs/ALLY-TEST-PLAN.md`.
