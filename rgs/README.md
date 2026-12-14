# emulatorlauncher_rgs.exe (branch `rgs`)

RetroBat's emulatorLauncher with the RGS arcade loaders, as the RGS Batocera repository runs
them (`system/rgs/generators/linuxloader`, `system/rgs/generators/windows-arcade-loader`):

* **linuxloader**: the RGS fork's Windows build (linuxloader repository, branch
  `rawthrills-windows`) for the Linux arcade games (Raw Thrills, Gaelco, Global VR, IGS PC...).
  `Generators/Linuxloader.Rgs.cs`. The Sega Lindbergh system keeps the upstream generator.
* **windows-arcade-loader**: the Windows Arcade Loader's native Windows build
  (`WINDOWS_LAUNCHER=1 ./build.sh`: `arcade-launcher.exe`) for the Windows arcade games
  (Type X / X2, NESiCAxLive, RingEdge, ES3, Konami PC...).
  `Generators/WindowsArcadeLoader.Generator.cs`.

The build is `emulatorlauncher_rgs.exe` (`AssemblyName`), with `EmulatorLauncher.Common.dll`
merged into it (ILMerge, Release): it sits beside RetroBat's `emulatorLauncher.exe` in
`emulationstation\` without replacing its files. Everything else is upstream emulatorLauncher:
the systems switched to it keep all their other emulators.

## Install

```
RetroBat\
  emulationstation\
    emulatorlauncher_rgs.exe
    .emulationstation\
      es_systems_rgsloaders.cfg            (rgs\emulationstation)
      es_features_linuxloader_rgs.cfg
      es_features_windowsarcadeloader.cfg
  emulators\
    linuxloader\              linuxloader.exe, ll-deps\, linuxloader64.exe, ll-deps64\
    windows-arcade-loader\    arcade-launcher.exe, mount.exe, payloads\, systemprofiles\, launcher.yaml
```

RetroBat's installer no longer installs nor updates `emulators\linuxloader` (the RGS fork goes
there, and also runs the Lindbergh games). The squashfs images need WinFsp: emulatorLauncher's
`mount.exe` for linuxloader (writes kept in `saves\<system>\<image name>`), the loader's own
`mount.exe` for windows-arcade-loader.

`es_systems_rgsloaders.cfg` replaces the systems it names (ES merges `es_systems_*.cfg` over
`es_systems.cfg`, tag by tag): their command becomes `emulatorlauncher_rgs.exe`. It is generated
from the RGS Batocera configs:

```
python3 rgs/tools/gen-es-systems.py <RGS Batocera>/system/configs/emulationstation > rgs/emulationstation/es_systems_rgsloaders.cfg
```

## Roms

* linuxloader: the game directory (`<name>.pc`), a file in it, or the directory as
  `<name>.squashfs`. The kind of game (driving, guns, 64-bit g7...) comes from the name, as on
  Batocera: Halo, Centipede Chaos, Minecraft Dungeons and Nitro Trucks run on
  `linuxloader64.exe`.
* windows-arcade-loader: the dump's `<gameid>.windowsloader`, the dump directory (`<name>.pc`)
  or the dump as `<name>.squashfs`.

## Controls

* linuxloader reads the XInput pads, the keyboard, the mouse and the raw input guns itself; a
  wheel after `setup-wheel.bat` (`%LOCALAPPDATA%\linuxloader\wheel.ini`). The generator writes
  `emulators\linuxloader\linuxloader_rgs.ini` from the ES options: two guns are read on their
  own (`ENABLE_RAW_GUNS`) with `use_guns`, or in the gun games when a lightgun is plugged, the
  players by ES's gun order (`gun_index_revert`). Hotkey + Start closes the game.
* windows-arcade-loader maps the devices as the game's profile says (its GUI's
  `userprofiles\`); ES's player order is passed in `WAL_PLAYER_PADS` (SDL paths). The ES options
  go to `userprofiles\es-options.yaml`, a layer over the game's profile. Hotkey + Start kills the
  game, the launcher then unmounts and quits.

Sinden guns: `Lightgun.exe` is started for both loaders when a Sinden is plugged in.
