# Bryce Classic for Windows 10/11

Run **Bryce 3D** (1997) and **Bryce 4** (1999) on a modern Windows PC from your own disc,
full screen and sharp, without a virtual machine.

The original 1990s installers freeze or refuse to run on 64-bit Windows. This project skips
them: it unpacks the program straight from your disc image, registers Bryce 4 with the
serial check that is on that same disc, and adds **BryceScale**, a small tool that enlarges
Bryce's fixed 640×480 window to fill your screen.

## You need your own copy

This repository contains **no Bryce or MetaCreations files**. You need:

- an ISO image of your own Bryce 3D or Bryce 4 CD, and
- for Bryce 4, the serial number from your box or CD sleeve.

## Install (one step)

1. Download `BryceClassic.zip` from Releases and unzip it anywhere.
2. Double-click **BryceSetup.exe** and pick your `.iso`.

It installs to `%LOCALAPPDATA%\Programs` (no admin rights needed) and adds Start menu and
desktop shortcuts that open Bryce full screen. Run it again with the other disc to install
the other version.

Keep your `.iso` where it was when you installed. Bryce 4 checks for its CD after
registering and reads its content libraries from it, so the shortcut mounts your image
while Bryce runs and unmounts it afterwards, just like having the disc in the drive.

## BryceScale

| Key | What it does |
|---|---|
| Ctrl+Alt+= / Ctrl+Alt+- | zoom in / out (1x, 1.5x, 2x ... up to the biggest that fits; starts at 1x and remembers your pick) |
| Ctrl+Alt+B | scaling on/off |
| Ctrl+Alt+S | picture: crisp / smooth / sharp |
| Ctrl+Alt+R | re-measure Bryce's window |

Move the pointer into the black bar left of the picture for the menu: **Render** (Bryce's
own Ctrl+R, *Resume Render*), **Save render to PC** (PNG in `Pictures\Bryce Renders`),
a **Zoom** slider (1x up to the biggest that fits), open or change that folder, picture
mode, pause, and **Close Bryce**. The menu is there at every zoom, 1x included.

At 1x the pointer moves freely. Zoomed in, while Bryce is in front, the pointer is kept
inside Bryce and slowed to match the zoom; it is released for Open/Save boxes and other
programs. Settings and a small log live in
`%LOCALAPPDATA%\BryceScale`.

## Build from source

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

Uses the C# compiler that comes with Windows (.NET Framework 4). Output goes to `dist\`.

## Credits

- InstallShield 5 cabinet layout: [unshield](https://github.com/twogood/unshield) (MIT).
- PKWARE "explode" decompression ported from [setup30](https://github.com/ostrich/setup30) (MIT), see `THIRD_PARTY_NOTICES.md`.
- InstallShield 3 archive layout cross-checked with [idecomp](https://github.com/lephilousophe/idecomp).

Bryce is a trademark of its owner. This project is not affiliated with DAZ 3D or MetaCreations.
