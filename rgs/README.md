# emulatorlauncher-pixn.exe (branch `rgs`)

RetroBat's emulatorLauncher with the Pixn arcade loaders, as the RGS Batocera repository runs
them (`system/rgs/generators/linuxloader`, `system/rgs/generators/windows-arcade-loader`).
Each loader is its own ES emulator, with its own folder in `emulators\`. RetroBat's
`linuxloader` (Sega Lindbergh, `emulators\linuxloader`) is left as it is.

* **pixn-linux-arcade-loader**: the Windows build of the linuxloader fork (linuxloader
  repository, branch `rawthrills-windows`), for the Linux arcade games (Raw Thrills, Gaelco,
  Global VR, IGS PC...). Code: `Generators/Linuxloader.Rgs.cs`.
* **pixn-windows-arcade-loader**: the Windows Arcade Loader's native Windows build
  (`WINDOWS_LAUNCHER=1 ./build.sh`, which makes `arcade-launcher.exe`), for the Windows arcade
  games (Type X / X2, NESiCAxLive, RingEdge, ES3, Konami PC...).
  Code: `Generators/WindowsArcadeLoader.Generator.cs`.

The build is `emulatorlauncher-pixn.exe` (`AssemblyName`). `EmulatorLauncher.Common.dll` is
merged into it (ILMerge, Release), so it sits beside RetroBat's `emulatorLauncher.exe` in
`emulationstation\` and replaces none of its files. Everything else is upstream emulatorLauncher,
so the systems switched to it keep all their other emulators.

## Install

```
RetroBat\
  emulationstation\
    emulatorlauncher-pixn.exe
    .emulationstation\
      es_systems_pixn.cfg                              (rgs\emulationstation)
      es_features_pixn-linux-arcade-loader.cfg
      es_features_pixn-windows-arcade-loader.cfg
  emulators\
    pixn-linux-arcade-loader\     linuxloader.exe, ll-deps\, linuxloader64.exe, ll-deps64\
    pixn-windows-arcade-loader\   arcade-launcher.exe, mount.exe, payloads\, systemprofiles\, launcher.yaml
```

emulatorLauncher also looks for a loader folder beside the exe, then in `system\emulators\` and
`system\`. Another place can be set in `emulationstation\emulatorLauncher.cfg`:

```
pixn-linux-arcade-loader=D:\arcade\pixn-linux-arcade-loader
pixn-windows-arcade-loader=D:\arcade\pixn-windows-arcade-loader
```

The squashfs images need WinFsp. pixn-linux-arcade-loader mounts them with emulatorLauncher's
`mount.exe` and keeps the writes in `saves\<system>\<image name>`. pixn-windows-arcade-loader
mounts them with its own `mount.exe`.

`es_systems_pixn.cfg` replaces the systems it names: ES merges `es_systems_*.cfg` over
`es_systems.cfg`, tag by tag, so the command of those systems becomes `emulatorlauncher-pixn.exe`.
The file is generated from the RGS Batocera configs:

```
python3 rgs/tools/gen-es-systems.py <RGS Batocera>/system/configs/emulationstation > rgs/emulationstation/es_systems_pixn.cfg
```

## Roms

* **pixn-linux-arcade-loader**: the game directory (`<name>.pc`), a file in it, or the directory
  as `<name>.squashfs`. The kind of game (driving, guns, 64-bit g7...) comes from the name, as on
  Batocera. Halo, Centipede Chaos, Minecraft Dungeons and Nitro Trucks run on `linuxloader64.exe`.
* **pixn-windows-arcade-loader**: the dump's `<gameid>.windowsloader`, the dump directory
  (`<name>.pc`), or the dump as `<name>.squashfs`.

## Controls

* **pixn-linux-arcade-loader** reads the XInput pads, the keyboard, the mouse and the raw input
  guns itself. A wheel works after `setup-wheel.bat` (`%LOCALAPPDATA%\linuxloader\wheel.ini`).
  The generator writes `emulators\pixn-linux-arcade-loader\linuxloader_pixn.ini` from the ES
  options. Two guns are read on their own (`ENABLE_RAW_GUNS`) with `use_guns`, or in the gun
  games when a lightgun is plugged in. The players follow ES's gun order (`gun_index_revert`).
  Hotkey + Start closes the game.
* **pixn-windows-arcade-loader** maps the devices as the game's profile says (the profiles of its
  GUI, in `userprofiles\`). ES's player order is passed in `WAL_PLAYER_PADS` (SDL paths). The ES
  options go to `userprofiles\es-options.yaml`, a layer over the game's profile.
  Hotkey + Start kills the game; the launcher then unmounts and quits.

Sinden guns: `Lightgun.exe` is started for both loaders when a Sinden is plugged in.
