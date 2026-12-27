# Can the widget do it without putting files in the game?

Short answer: **no**, not for upscaling or frame generation. This page records why, so nobody
re-opens the question every few weeks, and what the file-free alternatives actually are.

## Why the engine has to be inside the game

OptiScaler describes itself as a middleware that "intercepts upscaler calls from the game
(Inputs) and redirects them to the chosen upscaling backend (Output)". Those calls happen inside
the game's process. Its own install instruction is "extract all of the Optiscaler files by the
main game exe", which is the proxy-DLL approach XAX uses.
- https://github.com/optiscaler/OptiScaler#how-it-works
- https://github.com/optiscaler/OptiScaler/wiki/Manual-Installation

A Game Bar widget cannot do that: "an Xbox Game Bar widget is a Windows UWP XAML app that has a
XAML view rendered into Xbox Game Bar's UI", and a UWP app runs in an app container.
- https://learn.microsoft.com/en-us/xbox/game-bar/overview

## The one route that is technically possible, and why we are not taking it

XAX already ships a full-trust companion (`windows.fullTrustProcess`,
`Host\IlionHud.Host.exe`, `runFullTrust`), and full trust means it could inject a module into the
game. It buys nothing:
- the module still loads into the game; "no DLL in the game folder" only moves the file to
  `%LOCALAPPDATA%`;
- it has to race the game's own device creation, where a proxy DLL is already in place at
  process start;
- OptiScaler's settings mostly need "a restart or resolution change" to take effect anyway
  (Config.md), so live adjustment was never on the table.

## Anti-cheat

OptiScaler's own warning: "Do not use this mod with online games. It may trigger anti-cheat
software and cause bans!" (wiki, Installation). Injection is the classic cheat vector, so it
raises that risk rather than lowering it. XAX keeps refusing anti-cheat games outright.

## The file-free options that do exist

| Option | What it is | Cost |
|---|---|---|
| AMD Fluid Motion Frames 2 | driver-level frame gen, DX11/12/Vulkan/OpenGL, nothing in the game folder | no motion vectors, so below FSR quality; wants ~45+ base FPS, VSync off, fullscreen/borderless; **ASUS says Xbox Game Bar itself "disrupts AFMF functions"** |
| Lossless Scaling (Steam) | external post-process frame gen, no access to the game | visibly worse generated frames than FSR 3 / DLSS 3 (Digital Foundry) |
| RSR, Radeon Chill, HYPR-RX | driver scaling and power features | not FSR 4, not XeFG |

Sources: https://rog.asus.com/au/articles/guides/how-to-increase-fps-on-the-rog-ally-with-fsr-3-and-afmf/ ,
https://www.windowscentral.com/gaming/afmf-2-is-on-rog-ally-what-that-means-for-you ,
https://www.digitalfoundry.net/articles/digitalfoundry-2024-frame-generation-from-a-third-party-app-lossless-scaling-tested

## What that leaves for XAX

1. Keep the engine in the game; the widget stays the control surface.
2. A per-game advice mode for AFMF 2, not an install: the widget says whether AFMF is the better
   pick for that game and warns that the overlay and AFMF interfere.
3. Warn on double frame generation: AFMF on plus ILION's frame gen on is two generators stacked.
