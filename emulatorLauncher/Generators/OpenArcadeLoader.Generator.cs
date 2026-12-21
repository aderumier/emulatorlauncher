using EmulatorLauncher.Common;
using EmulatorLauncher.Common.EmulationStation;
using EmulatorLauncher.Common.Lightguns;
using EmulatorLauncher.PadToKeyboard;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace EmulatorLauncher
{
    // Pixn: the arcade games of the Open Arcade loader, as the RGS Batocera generator
    // (rgs/generators/openarcadeloader/openArcadeLoaderGenerator.py) runs them.
    //
    // arcade-loader.exe (release open-arcade-loader-win64.zip) runs each game as its dump says:
    // a Windows game (Taito Type X / X2, NESiCAxLive, RingEdge, Namco ES3, Konami PC...:
    // <gameid>.windowsloader) with its system's I/O emulated by the payload DLLs, a Linux game
    // (Raw Thrills, Global VR, IGS, Gaelco...: <gameid>.linuxloader) through its own
    // linuxloader\linuxloader.exe. Either way the launcher reads the pads, keyboards, wheels and
    // guns itself, as the game's profile says (systemprofiles\<system>\<gameid>.yaml).
    //
    // The rom is a game dump directory holding its dump file (ES may list that file), or the
    // dump packed as a .squashfs image: the launcher mounts it itself (mount.exe, WinFsp).
    //
    // The ES options are written as an extra profile layer (--profile), merged over the game's
    // profile: only the options set in ES, so a game's own setting stays unless the user picks
    // another.
    //
    // Layout of the emulator folder (emulators\openarcadeloader, the zip's openarcadeloader\):
    //   arcade-loader.exe, mount.exe, payloads\, systemprofiles\, linuxloader\, launcher.yaml,
    //   userprofiles\ (the GUI's profiles, and es-options.yaml written here)
    class OpenArcadeLoaderGenerator : Generator
    {
        private const string Name = "openarcadeloader";

        public override ProcessStartInfo Generate(string system, string emulator, string core, string rom, string playersControllers, ScreenResolution resolution)
        {
            string path = AppConfig.GetFullPath(Name);
            if (string.IsNullOrEmpty(path))
            {
                SimpleLogger.Instance.Error("[Generator] " + Name + ": no emulators\\" + Name + " folder.");
                return null;
            }

            string exe = Path.Combine(path, "arcade-loader.exe");
            if (!File.Exists(exe))
            {
                SimpleLogger.Instance.Error("[Generator] " + Name + ": " + exe + " not found.");
                return null;
            }

            // the game's name for its bezel: the dump directory's, else the file's (image, dump file)
            string romName = Directory.Exists(rom) ? Path.GetFileName(rom.TrimEnd('\\', '/')) : Path.GetFileNameWithoutExtension(rom);

            // A dump directory (<name>.pc): its <gameid>.windowsloader or <gameid>.linuxloader file
            if (Directory.Exists(rom))
            {
                string dumpFile = Directory.GetFiles(rom, "*.windowsloader").Concat(Directory.GetFiles(rom, "*.linuxloader")).OrderBy(f => f).FirstOrDefault();
                if (dumpFile == null)
                    throw new ApplicationException("No .windowsloader nor .linuxloader file in " + rom);
                rom = dumpFile;
            }

            // emulatorLauncher quits the game itself (hotkey + start), no internal pad combo (back + start:
            // coin + start on arcade panels with coin on select).
            var top = new List<string>();
            var input = new List<string> { "exit_combo: []" };
            var env = new List<string>();

            // rotation / bezel of the dumps that ship a ReShade setup (vertical games)
            string reshade = SystemConfig["wal_reshade"];
            if (reshade == "0" || reshade == "1")
                top.Add("reshade: " + YamlBool(reshade == "1"));

            string renderer = SystemConfig["wal_renderer"];
            if (renderer == "dxvk" || renderer == "wined3d")
                top.Add("dxvk: " + YamlBool(renderer == "dxvk"));

            string mouseGuns = SystemConfig["wal_mouse_guns"];
            if (mouseGuns == "0" || mouseGuns == "1")
                input.Add("guns_mouse: " + YamlBool(mouseGuns == "1"));

            string keyboard = SystemConfig["wal_keyboard"];
            if (keyboard == "0" || keyboard == "1")
                input.Add("keyboard_enabled: " + YamlBool(keyboard == "1"));

            // Native Sinden frame: the system/game lightgun border settings, with an explicit
            // loader override when chosen. Auto still gates activation on the game's gun profile.
            string borderMode = SystemConfig.isOptSet("bordersmode") ? SystemConfig["bordersmode"] : "auto";
            if (borderMode == "auto" && SystemConfig.isOptSet("controllers.guns.bordersmode"))
                borderMode = SystemConfig["controllers.guns.bordersmode"];
            string border = borderMode == "hidden" ? "0" : borderMode == "force" ? "1" : "auto";
            string borderOverride = SystemConfig["wal_sinden_border"];
            if (borderOverride == "auto" || borderOverride == "0" || borderOverride == "1")
                border = borderOverride;
            env.Add("WAL_SINDEN_BORDER: " + YamlString(border));
            env.Add("WAL_SINDEN_BORDER_SIZE: " + YamlString(FirstSet("wal_sinden_border_size", "controllers.guns.borderssize") ?? "medium"));
            env.Add("WAL_SINDEN_BORDER_COLOR: " + YamlString(FirstSet("wal_sinden_border_color", "controllers.guns.borderscolor") ?? "white"));

            bool sinden = RawLightgun.IsSindenLightGunConnected();
            env.Add("WAL_SINDEN_DETECTED: " + YamlString(sinden ? "1" : "0"));
            if (sinden)
            {
                // the Sinden guns aim as absolute mice through Lightgun.exe
                Guns.StartSindenSoftware();
            }

            // games whose picture the payload scales to the screen (Gashaaaan)
            string keepAspect = SystemConfig["keep_aspect_ratio"];
            if (keepAspect == "on" || keepAspect == "off")
                env.Add("WAL_KEEP_ASPECT_RATIO: " + YamlString(keepAspect == "on" ? "1" : "0"));

            // the common crosshair option of the games able to show crosshairs
            string crosshair = SystemConfig["wal_crosshair"];
            if (crosshair == "0" || crosshair == "1")
                env.Add("WAL_CROSSHAIR: " + YamlString(crosshair));

            // the common free play option (the loader's default: on)
            string freeplay = SystemConfig["wal_freeplay"];
            if (freeplay == "0" || freeplay == "1")
                env.Add("WAL_FREEPLAY: " + YamlString(freeplay));

            // two linked instances, for the games whose profile can run split screen
            string splitscreen = SystemConfig["wal_splitscreen"];
            if (splitscreen == "off" || splitscreen == "vertical" || splitscreen == "horizontal" || splitscreen == "monitors")
                env.Add("WAL_SPLITSCREEN: " + YamlString(splitscreen));

            string players = SystemConfig["wal_splitscreen_players"];
            if (players == "2" || players == "3" || players == "4")
                env.Add("WAL_SPLITSCREEN_PLAYERS: " + YamlString(players));

            var lines = new List<string>(top);
            lines.Add("input:");
            lines.AddRange(input.Select(l => "  " + l));
            lines.Add("env:");
            lines.AddRange(env.Select(l => "  " + l));

            string layer = Path.Combine(path, "userprofiles", "es-options.yaml");
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(layer));
                File.WriteAllText(layer, string.Join("\n", lines) + "\n");
                SimpleLogger.Instance.Info("[Generator] " + Name + " options " + layer + ":\r\n" + string.Join("\r\n", lines));
            }
            catch (Exception ex)
            {
                SimpleLogger.Instance.Error("[Generator] " + Name + ": unable to write " + layer + ": " + ex.Message);
                layer = null;
            }

            var args = new List<string> { "run", "\"" + rom.TrimEnd('\\') + "\"", "--root", "\"" + path.TrimEnd('\\') + "\"" };
            if (layer != null)
            {
                args.Add("--profile");
                args.Add("\"" + layer + "\"");
            }

            // BEZEL off: black around the picture (neither the profile's bezel nor a custom one);
            // else the game's own bezel from the decorations, over the profile's
            if (SystemConfig["wal_bezel"] == "0")
                args.Add("--no-bezel");
            else
            {
                string bezel = GameBezel(system, romName);
                if (bezel != null)
                {
                    SimpleLogger.Instance.Info("[Generator] " + Name + ": custom bezel " + bezel);
                    args.Add("--bezel");
                    args.Add("\"" + bezel + "\"");
                }
            }

            var psi = new ProcessStartInfo()
            {
                FileName = exe,
                Arguments = string.Join(" ", args),
                WorkingDirectory = path,
                UseShellExecute = false,
            };

            // ES's player order (P1 first) by SDL device path: the launcher gives the players in
            // it, under the GUI's priority list (userprofiles\players.yaml)
            string pads = PlayerPads();
            if (!string.IsNullOrEmpty(pads))
                psi.EnvironmentVariables["WAL_PLAYER_PADS"] = pads;

            // the launcher draws the Sinden frame itself
            SystemConfig["forceNoBezel"] = "1";

            return psi;
        }

        /// <summary>
        /// The user's own bezel for this game, as Batocera's generator finds it: the gamelist's bezel
        /// (when no decoration set is chosen), else <set>\games\<system>\<rom>.png or
        /// <set>\games\<rom>.png in decorations\ then system\decorations\. <set>: the DECORATION
        /// setting, unset: any set holding one, "none": no custom bezel. The system and default
        /// bezels are not used: a game's picture is its own shape (4:3, 16:9, portrait...).
        /// </summary>
        private string GameBezel(string system, string romName)
        {
            string set = SystemConfig["bezel"];
            if (set == "none")
                return null;

            if (string.IsNullOrEmpty(set) && Program.CurrentGame != null && !string.IsNullOrEmpty(Program.CurrentGame.Bezel) && File.Exists(Program.CurrentGame.Bezel))
                return Path.GetFullPath(Program.CurrentGame.Bezel);

            var roots = new List<string>();
            foreach (var key in new[] { "decorations", "system.decorations" })
            {
                string root = AppConfig.GetFullPath(key);
                if (!string.IsNullOrEmpty(root) && Directory.Exists(root) && !roots.Contains(root, StringComparer.OrdinalIgnoreCase))
                    roots.Add(root);
            }

            var sets = new List<string>();
            foreach (var root in roots)
            {
                if (!string.IsNullOrEmpty(set))
                    sets.Add(Path.Combine(root, set));
                else
                {
                    try { sets.AddRange(Directory.GetDirectories(root).OrderBy(d => d, StringComparer.OrdinalIgnoreCase)); }
                    catch { }
                }
            }

            foreach (var dir in sets)
            {
                foreach (var png in new[] { Path.Combine(dir, "games", system, romName + ".png"), Path.Combine(dir, "games", romName + ".png") })
                {
                    if (File.Exists(png))
                        return Path.GetFullPath(png);
                }
            }

            return null;
        }

        private static string PlayerPads()
        {
            if (Program.Controllers == null)
                return null;

            var paths = new List<string>();
            foreach (var c in Program.Controllers.Where(c => c.Config != null && !c.IsKeyboard).OrderBy(c => c.PlayerIndex))
            {
                string p = null;
                try { p = c.Sdl3Controller != null ? c.Sdl3Controller.Path : null; }
                catch { }

                if (string.IsNullOrEmpty(p))
                    p = c.DevicePath;

                if (!string.IsNullOrEmpty(p))
                    paths.Add(p);
            }

            return string.Join(";", paths);
        }

        private string FirstSet(params string[] keys)
        {
            foreach (var key in keys)
                if (SystemConfig.isOptSet(key) && !string.IsNullOrEmpty(SystemConfig[key]))
                    return SystemConfig[key];
            return null;
        }

        private static string YamlBool(bool value)
        {
            return value ? "true" : "false";
        }

        private static string YamlString(string value)
        {
            return "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
        }

        public override PadToKey SetupCustomPadToKeyMapping(PadToKey mapping)
        {
            // Exit (hotkey + start, whatever window has the focus: the game's process is not the
            // launcher): kill the launcher's children, the game first; the launcher then stops
            // its run (squashfs unmounted) and quits.
            return PadToKey.AddOrUpdateKeyMapping(mapping, "*", InputKey.hotkey | InputKey.start, () => KillGame());
        }

        private Process _launcher;

        private void KillGame()
        {
            var launcher = _launcher;
            if (launcher == null || launcher.HasExited)
                return;

            SimpleLogger.Instance.Info("[Generator] " + Name + ": exit, killing the game.");
            foreach (var pid in ProcessExtensions.GetChildrenProcessIds(launcher.Id).Reverse())
            {
                try
                {
                    using (var proc = Process.GetProcessById(pid))
                        proc.Kill();
                }
                catch { }
            }
        }

        public override int RunAndWait(ProcessStartInfo path)
        {
            // the game's processes are in the launcher's kill-on-close job, and in ours
            _launcher = Process.Start(path);
            Job.Current.AddProcess(_launcher);
            _launcher.WaitForExit();
            return 0;
        }

        // the base Cleanup closes the Sinden software it started
    }
}
