# Build and install

The package builds. Run 6 on `windows-2022` produced a signed MSIX in 3m24s and
uploaded it as the `ILION-HUD-msix` artifact, which also carries the `.cer` that
matches the signature. Getting there took four failures, all of them now fixed:
`AppServiceConnection.AppServiceName` (not `ServiceName`), `BatchRequest` as the
type `NewInstallAsync` takes, a `Windows.UI.Xaml.Input` using for `FocusManager`,
and the desktop-extension `SDKReference` that makes `FullTrustProcessLauncher`
visible. What has *not* happened is an install on the Ally X.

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

The release carries `XaxSetup.exe`, which is the route to use: double-click it, choose **Yes** on
the one Windows permission prompt, and it does everything below by itself, including closing an
app that is holding a framework package.

Doing it by hand, in this order (the framework packages first, or the `.msix` fails):

1. Copy `ilionhud.cer`, the `.msix` and the three `.appx` files to the Ally, all in one folder.
2. Double-click the `.cer` → **Install Certificate** → **Local Machine** → **Place all
   certificates in the following store** → **Browse** → **Trusted People** → finish.
3. Double-click each `.appx` (VCLibs, CoreRuntime, CoreFramework) and let Windows install it. If one
   says another app is using it (0x80073D02, usually Armoury Crate or Command Center), close that
   app first, or skip it when it is already installed at the same version.
4. Double-click the `.msix` → **Install**.

No admin shell, no script execution policy involved.

## What the build settled

- `windows-2022` does ship the UWP workload and SDK 10.0.22621, so CI can build this.
- The manifest as written is accepted: the game bar extension, the app service with
  `EntryPoint="IlionHud.Widget.App"`, the full-trust process and the proxy/stub block.
- msbuild signs while it packs when given `PackageCertificateKeyFile`; `signtool` is not
  needed. The certificate is generated per run, so the `.cer` from the same artifact is
  the one to trust.

## After it installs

Open Game Bar (Armoury Crate button on the Ally X, not an Xbox button), open the widgets
list, pick **Xbox Ally X**. See `docs/ALLY-TEST-PLAN.md`.

## Which configuration, and why the package names a "Debug" framework

`build/build.ps1` builds the widget with `/p:Configuration=Release` (the default), and the host
with `dotnet publish -c Release --self-contained`. Both are release builds.

The package still declares a dependency on `Microsoft.NET.CoreFramework.Debug.2.2`. That name is
historical, not a configuration leak: the widget sets `UseDotNetNativeToolchain=false`, so it runs
on the UWP .NET CoreCLR framework package, and that framework package is the one Microsoft ships
under the "Debug" name. Turning .NET Native on would replace it with
`Microsoft.NET.Native.Framework`/`Runtime` and give faster startup, at the cost of a build-time
AOT step; it is worth trying, but it is a build change, not a performance bug in the shipped app.

Whichever way it goes, the framework packages the app needs are published with every release, so
a clean machine can install it (see `docs/ALLY-TEST-PLAN.md`, section 0).
