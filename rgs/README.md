# emulatorlauncher-pixn.exe (branch `rgs`)

RetroBat's emulatorLauncher with the Open Arcade loader, as the RGS Batocera repository runs it
(`system/rgs/generators/openarcadeloader`).

**openarcadeloader** is the Windows Arcade Loader and the Linux loader behind one launcher,
`arcade-loader.exe` (release `open-arcade-loader-win64.zip`). It runs each game as its dump says:
* a Windows game (Type X / X2, NESiCAxLive, RingEdge, Namco ES3, Konami PC...:
  `<gameid>.windowsloader`), with its system's I/O emulated by the payload DLLs;
* a Linux game (Raw Thrills, Global VR, IGS PC, Gaelco...: `<gameid>.linuxloader`), through its
  own `linuxloader\linuxloader.exe`.

Code: `Generators/OpenArcadeLoader.Generator.cs`. RetroBat's own `linuxloader` emulator (Sega
Lindbergh, `emulators\linuxloader`) is left as upstream has it.

The build is `emulatorlauncher-pixn.exe` (`AssemblyName`), 64-bit like RetroBat.
`EmulatorLauncher.Common.dll` is merged into it (ILMerge, Release), so it sits beside RetroBat's
`emulatorLauncher.exe` in `emulationstation\` and replaces none of its files. Everything else is
upstream emulatorLauncher, so the systems switched to it keep all their other emulators.

## Install

```
RetroBat\
  emulationstation\
    emulatorlauncher-pixn.exe
    .emulationstation\
      es_systems_pixn.cfg                  (rgs\emulationstation)
      es_features_openarcadeloader.cfg
  emulators\
    openarcadeloader\     the zip's openarcadeloader\ folder: arcade-loader.exe, mount.exe,
                          payloads\, systemprofiles\, linuxloader\, launcher.yaml
```

emulatorLauncher also looks for the folder beside the exe, then in `system\emulators\` and
`system\`. Another place can be set in `emulationstation\emulatorLauncher.cfg`:

```
openarcadeloader=D:\arcade\openarcadeloader
```

The `.squashfs` images need WinFsp 1.10 or later: the launcher mounts them with its own
`mount.exe`. See the zip's `README.txt` for the rest (the games' runtimes, Developer Mode).

`es_systems_pixn.cfg` replaces the systems it names: ES merges `es_systems_*.cfg` over
`es_systems.cfg`, tag by tag, so the command of those systems becomes `emulatorlauncher-pixn.exe`.
Each system keeps Batocera's default emulator first: openarcadeloader, except cave3rd (FBNeo)
and gaelco (RetroBat's Demul). The file is generated from the RGS Batocera configs:

```
python3 rgs/tools/gen-es-systems.py <RGS Batocera>/system/configs/emulationstation > rgs/emulationstation/es_systems_pixn.cfg
```

## Roms

The game's dump directory (`<name>.pc`), its `<gameid>.windowsloader` or `<gameid>.linuxloader`
file, or the dump packed as `<name>.squashfs`.

## Controls and options

The launcher reads the pads, keyboards, wheels and guns itself, as the game's profile says (the
profiles of its GUI, in `userprofiles\`). ES's player order is passed in `WAL_PLAYER_PADS` (SDL
paths). The ES options go to `userprofiles\es-options.yaml`, a layer over the game's profile.
Hotkey + Start kills the game; the launcher then unmounts the image and quits.

Sinden guns: `Lightgun.exe` is started when a Sinden is plugged in, and the launcher draws the
border itself.

## Bezels

The launcher draws the bezels itself (RetroBat's are off for this emulator). By default a game
shows its profile's bezel. A game's own bezel image replaces it, passed with `--bezel`: the
gamelist's bezel, else `<set>\games\<system>\<rom>.png` or `<set>\games\<rom>.png` in
`decorations\` then `system\decorations\` (`<set>`: the DECORATION setting; any set when it is
unset; none with "none"). The system and default bezels are not used: each game's picture has
its own shape. The BEZEL option set to Off passes `--no-bezel`: plain black around the picture.
Both need a launcher newer than v0.20; Linux loader games have no bezel.
