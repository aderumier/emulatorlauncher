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
    // RGS: Windows arcade games (Taito Type X / X2, NESiCAxLive, Global VR, Namco ES3, Sega
    // RingEdge, Konami e-Amusement PC...) through the Windows Arcade Loader, as the RGS Batocera
    // generator (rgs/generators/windows-arcade-loader/windowsArcadeLoaderGenerator.py) runs them.
    //
    // arcade-launcher.exe (native Windows build: WINDOWS_LAUNCHER=1 ./build.sh) runs the game
    // with its system's I/O emulated by the payload DLLs and maps the pads, keyboards and guns
    // itself, as the game's profile says (systemprofiles\<system>\<gameid>.yaml).
    //
    // The rom is a game dump directory holding <gameid>.windowsloader (ES lists that file), or
    // the dump packed as a .squashfs image: the launcher mounts it itself (mount.exe, WinFsp).
    //
    // The ES options are written as an extra profile layer (--profile), merged over the game's
    // profile: only the options set in ES, so a game's own setting stays unless the user picks
    // another.
    //
    // Layout of the emulator folder (emulators\pixn-windows-arcade-loader):
    //   arcade-launcher.exe, mount.exe, payloads\, systemprofiles\, launcher.yaml, userprofiles\
    class WindowsArcadeLoaderGenerator : Generator
    {
        public override ProcessStartInfo Generate(string system, string emulator, string core, string rom, string playersControllers, ScreenResolution resolution)
        {
            string path = AppConfig.GetFullPath("pixn-windows-arcade-loader");
            if (string.IsNullOrEmpty(path))
                return null;

            string exe = Path.Combine(path, "arcade-launcher.exe");
            if (!File.Exists(exe))
            {
                SimpleLogger.Instance.Error("[Generator] pixn-windows-arcade-loader: " + exe + " not found.");
                return null;
            }

            // A dump directory (<name>.pc): its <gameid>.windowsloader file
            if (Directory.Exists(rom))
            {
                string dumpFile = Directory.GetFiles(rom, "*.windowsloader").OrderBy(f => f).FirstOrDefault();
                if (dumpFile == null)
                    throw new ApplicationException("No .windowsloader file in " + rom);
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
                SimpleLogger.Instance.Info("[Generator] pixn-windows-arcade-loader options " + layer + ":\r\n" + string.Join("\r\n", lines));
            }
            catch (Exception ex)
            {
                SimpleLogger.Instance.Error("[Generator] pixn-windows-arcade-loader: unable to write " + layer + ": " + ex.Message);
                layer = null;
            }

            var args = new List<string> { "run", "\"" + rom.TrimEnd('\\') + "\"", "--root", "\"" + path.TrimEnd('\\') + "\"" };
            if (layer != null)
            {
                args.Add("--profile");
                args.Add("\"" + layer + "\"");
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

            // the payload draws the Sinden frame itself
            SystemConfig["forceNoBezel"] = "1";

            return psi;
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

            SimpleLogger.Instance.Info("[Generator] pixn-windows-arcade-loader: exit, killing the game.");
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
