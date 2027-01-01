# Atsuko's Blood & Gore (SPT)

[Discord](https://discord.gg/sPKzxj6j3R) · [Patreon](https://www.patreon.com/cw/AtsukoK) · [Ko-fi](https://ko-fi.com/atsukok)

Client mod for SPT Tarkov, made with VR (SPT-VR) in mind, works flat too. Blood that lasts and moves, wounds and trickles on bodies, pools that spread, wall spatter and runs, arterial jets, head blowouts and gore, and bodies that open up with flesh, ribs and organs inside.

## Which download do I need?

| Your SPT version | Download | Source code |
|---|---|---|
| **SPT 4.1.x** | [Blood & Gore 5.11.5 for SPT 4.1](https://github.com/AtsukoK/Atsukos-Blood-and-Gore/releases/download/v5.11.5/Atsukos-Blood-and-Gore-5.11.5-for-SPT-4.1.zip) | branch [`spt-4.1`](https://github.com/AtsukoK/Atsukos-Blood-and-Gore/tree/spt-4.1) |
| **SPT 5.0.x** | [Blood & Gore 5.11.5 for SPT 5.0](https://github.com/AtsukoK/Atsukos-Blood-and-Gore/releases/download/v5.11.5/Atsukos-Blood-and-Gore-5.11.5-for-SPT-5.0.zip) | branch [`spt-5`](https://github.com/AtsukoK/Atsukos-Blood-and-Gore/tree/spt-5) |

The two are **not interchangeable**: the wrong one will not load. Since 5.11.5 both have the same version number, so look at the SPT version in the file name. Older versions: those that start with **1** are for SPT 4.1, those that start with **5** are for SPT 5.

## Install

1. Close the game.
2. Unzip into your SPT client folder (the one with `EscapeFromTarkov.exe`) and overwrite.
3. In Fika, everyone in the raid **and the host** (a headless host too) needs the same version.

Settings are in the F12 menu, and in the test range menu with a live picture: **[menu guide with short clips](https://atsukok.github.io/Atsukos-Blood-and-Gore/)**.

## This branch: SPT 5.0.x

- `client/src/`: the plugin (IL2CPP, BepInEx 6, .NET 10), gore part in `client/src/Gore`
- `client/fikalink/`: the Fika part, only loaded when Fika is installed
- `kit/`: shared build settings. Build `kit/AggrOpt` first, and set `Spt5Dir` to an SPT 5 install that has been started once
- `unity/BloodFlowAssets`: Unity 6 project that builds `Atsuko.BloodAndGore.bundle`

## Licence

Copyright (c) 2026 AtsukoK. Licensed under [Creative Commons BY-NC-ND 4.0](https://creativecommons.org/licenses/by-nc-nd/4.0/) (see `LICENSE`).

This source is public so it can be reviewed. You may read it and share the unmodified mod with credit. You may **not** re-upload modified versions, reuse its code, shaders, models or textures in other mods, or use any of it commercially without my permission. Ask on [Discord](https://discord.gg/sPKzxj6j3R) if you'd like to build on it.
