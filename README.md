# Bryce Classic for Windows 10/11

![Windows 10/11](https://img.shields.io/badge/Windows-10%20%7C%2011-2670a0)
![No admin needed](https://img.shields.io/badge/admin-not%20needed-2670a0)
![No VM](https://img.shields.io/badge/virtual%20machine-not%20needed-2670a0)
![License: MIT](https://img.shields.io/badge/license-MIT-d67c5c)

Run **Bryce 3D** (1997) and **Bryce 4** (1999) on a modern Windows PC from your own disc:
installed in one step, full screen, no virtual machine.

![Demo: pick your disc image, Setup unpacks Bryce 4, asks for the serial, then Bryce 4 opens full screen with the BryceScale menu](docs/demo.gif)

*From disc image to full-screen Bryce 4. This is a composite: Setup's windows as drawn by `BryceSetup.exe --preview`,
then real captures of Bryce 4 on Windows 11, enlarged the way BryceScale does it, next to the menu's own `--preview` drawing
(BryceScale hides itself from screen capture, so a plain recording would not show it).*

## Why

The original 1990s installers freeze or refuse to run on 64-bit Windows, and once Bryce is
running it is a fixed 640×480 window in the middle of a modern screen. Bryce Classic fixes both:

- **BryceSetup** unpacks Bryce straight from your disc image, registers Bryce 4 with the serial
  check that is on that same disc, and adds shortcuts.
- **BryceScale** enlarges Bryce to fill your screen and adds a small menu for rendering, saving
  renders and zooming.

## What you get

- **One-step install.** Pick your `.iso` and you're done. No admin rights, nothing written outside your user folder.
- **Your disc, mounted for you.** Bryce wants its CD. The shortcut mounts your image while Bryce runs and unmounts it after.
- **Full screen, sharp.** Zoom from 1x up to the biggest size that fits, in crisp, smooth or sharp pixels.
- **Save renders to your PC.** One click saves the picture as a PNG in `Pictures\Bryce Renders`.
- **Feels like Bryce.** Setup and the menu use Bryce 4's own stone, teal and terracotta look.
- **Small.** Two exes, about 34 KB zipped, built with the C# compiler that ships with Windows.

## Screenshots

![Bryce 4 on Windows 11, enlarged by BryceScale with its menu open](docs/bryce4-fullscreen.png)

*Bryce 4 on Windows 11 at 1.5x with the BryceScale menu open. BryceScale hides itself from screen capture,
so this picture is a capture of Bryce enlarged the way BryceScale does it, next to the menu's own `--preview` drawing.*

| Bryce 4, as rendered on Windows 11 | Bryce 3D on Windows 11 |
|---|---|
| ![Bryce 4 render of a desert terrain under a cloudy sky](docs/bryce4-render.png) | ![Bryce 3D with a terrain and shapes in its wireframe view](docs/bryce3d.png) |

Setup, start to finish:

| 1. Pick your disc | 2. Bryce 4 only: your serial | 3. Done |
|---|---|---|
| ![Bryce Setup welcome window](docs/setup-welcome.png) | ![Register Bryce 4 window with name and serial fields](docs/setup-register.png) | ![Bryce 4 is installed window](docs/setup-done.png) |

## You need your own copy

This repository contains **no Bryce or MetaCreations files**. You need:

- an ISO image from Internet archive [Bryce 4](https://archive.org/details/bryce4) & [Bryce 3D](https://archive.org/details/Bryce3DCD)
- and keys are Bryce_4:BF00WBB-0000000-CUY & Bryce_3D:BDZPLED-070-0000000-NBA-001-HBUVMLF.

Your serial is checked on your PC by the disc's own checker and never sent anywhere.

## Install

1. Download `BryceClassic.zip` from [Releases](../../releases) and unzip it anywhere.
2. Double-click **BryceSetup.exe** and pick your `.iso`.

It installs to `%LOCALAPPDATA%\Programs` and adds Start menu and desktop shortcuts that open
Bryce full screen. Run it again with the other disc to install the other version.

Keep your `.iso` where it was when you installed. Bryce 4 checks for its CD after
registering and reads its content libraries from it, so the shortcut mounts your image
while Bryce runs and unmounts it afterwards, just like having the disc in the drive.

> Windows may say *"Windows protected your PC"* the first time, because the exes are not
> code-signed. Click **More info**, then **Run anyway**. You can also build them yourself (below).

## Using BryceScale

Move the pointer into the black bar left of the picture for the menu:

- **Zoom** slider, from 1x up to the biggest that fits
- **Render** (Bryce's own Ctrl+R, *Resume Render*)
- **Save render to PC**, plus open or change that folder
- **Picture**: crisp, smooth or sharp
- **Pause scaling** and **Close Bryce**

| Key | What it does |
|---|---|
| Ctrl+Alt+= / Ctrl+Alt+- | zoom in / out (starts at 1x and remembers your pick) |
| Ctrl+Alt+B | scaling on/off |
| Ctrl+Alt+S | picture: crisp / smooth / sharp |
| Ctrl+Alt+R | re-measure Bryce's window |

At 1x the pointer moves freely. Zoomed in, while Bryce is in front, the pointer is kept
inside Bryce and slowed to match the zoom; it is released for Open/Save boxes and other
programs.

## Troubleshooting

- **"Unable to Verify CD"**: your `.iso` was moved or renamed since you installed. Put it
  back, or run BryceSetup again and pick it in its new place.
- **Picture in the wrong place**: press Ctrl+Alt+R to re-measure.
- **Anything else**: settings and a small log are in `%LOCALAPPDATA%\BryceScale`.
  Please attach `log.txt` when you open an issue.

## Build from source

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

Uses the C# compiler that comes with Windows (.NET Framework 4). Output goes to `dist\`, and the
build runs BryceScale's self-test. `BryceScale.exe --preview menu.png` and
`BryceSetup.exe --preview <folder>` draw the menu and Setup's windows to PNG files.

## Similar projects

- [BryceDock](https://github.com/RaymonDev/BryceDock) runs Bryce 3D in your web browser through Docker,
  32-bit Wine and noVNC, on Linux, Windows or macOS (including Apple Silicon).
- [Bryce for Apple Silicon Macs](https://github.com/highda/bryce-macos-installer) turns your own Bryce 2,
  Bryce 3D or Bryce 4 CD into a Mac app, using a small Linux VM with Wine and FEX.

Bryce Classic is for Windows 10 and 11: Bryce 3D and Bryce 4 run natively, with no VM, Docker or Wine.

## Credits

- InstallShield 5 cabinet layout: [unshield](https://github.com/twogood/unshield) (MIT).
- PKWARE "explode" decompression ported from [setup30](https://github.com/ostrich/setup30) (MIT), see `THIRD_PARTY_NOTICES.md`.
- InstallShield 3 archive layout cross-checked with [idecomp](https://github.com/lephilousophe/idecomp).

Bryce is a trademark of its owner. This project is not affiliated with DAZ 3D or MetaCreations.
Screenshots were taken from an owned copy of Bryce running with this project.
