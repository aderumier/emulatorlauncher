using EmulatorLauncher.Common;
using EmulatorLauncher.Common.Lightguns;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace EmulatorLauncher
{
    // RGS: the custom arcade systems (Raw Thrills, Gaelco, Global VR, Namco ES1, IGS...) through
    // the RGS linuxloader fork (branch rawthrills-windows), as the RGS Batocera generator
    // (rgs/generators/linuxloader/linuxloaderGenerator.py) runs them on Linux.
    //
    // The emulator folder holds linuxloader.exe (32-bit games) and its ll-deps\, and
    // linuxloader64.exe (the 64-bit g7 games: Halo, Centipede Chaos, Minecraft Dungeons,
    // Nitro Trucks) and its ll-deps64\. The Sega Lindbergh games keep the upstream generator.
    //
    // The rom is the game directory or a file in it, or the directory packed as a .squashfs
    // image: mounted with its writes kept in saves\<system>\<image name>.
    //
    // On Windows linuxloader reads the XInput pads, the keyboard, the mouse and the raw input
    // guns itself (the wheel through its setup-wheel.bat, %LOCALAPPDATA%\linuxloader\wheel.ini):
    // the generator only writes the settings file, from the ES options.
    partial class LinuxloaderGenerator
    {
        // Systems of the upstream generator (Sega Lindbergh, its own games layout).
        private static readonly HashSet<string> _upstreamSystems = new HashSet<string>(StringComparer.InvariantCultureIgnoreCase) { "lindbergh" };

        // Game kinds run by linuxloader64.exe.
        private static readonly HashSet<string> _kinds64 = new HashSet<string>() { "halo", "centipede", "minecraft", "nitrotrucks" };

        // Game kinds aimed with guns or a mouse.
        private static readonly HashSet<string> _gunKinds = new HashSet<string>() { "gun", "halo", "ghostbusters", "dond" };

        private static bool IsRgsSystem(string system)
        {
            return !_upstreamSystems.Contains(system);
        }

        private ProcessStartInfo GenerateRgs(string system, string emulator, string rom, ScreenResolution resolution)
        {
            string path = AppConfig.GetFullPath("linuxloader");
            _path = path;
            if (string.IsNullOrEmpty(path))
                return null;

            // the game's name: the directory or image, not a file in the directory
            bool romIsDumpFile = File.Exists(rom) && !Path.GetExtension(rom).ToLowerInvariant().Contains("squashfs");
            string romName = Path.GetFileName((romIsDumpFile ? Path.GetDirectoryName(rom) : rom).TrimEnd('\\', '/'));
            _romName = Path.GetFileNameWithoutExtension(romName);
            string kind = RgsGameKind(romName);

            string exe = Path.Combine(path, _kinds64.Contains(kind) ? "linuxloader64.exe" : "linuxloader.exe");
            if (!File.Exists(exe))
            {
                SimpleLogger.Instance.Error("[Generator] linuxloader: " + exe + " not found.");
                return null;
            }

            // The game directory: a .squashfs image mounted (writes in saves\<system>\<name>)
            string gameDir;
            if (Directory.Exists(rom))
                gameDir = rom;
            else if (Path.GetExtension(rom).ToLowerInvariant().Contains("squashfs"))
                gameDir = TryUnZipGameIfNeeded(system, rom, true, true);
            else
                gameDir = Path.GetDirectoryName(rom);

            if (string.IsNullOrEmpty(gameDir) || !Directory.Exists(gameDir))
                throw new ApplicationException("Unable to find the game directory of " + rom);

            gameDir = RgsGameDir(gameDir);

            SimpleLogger.Instance.Info("[Generator] linuxloader (RGS): " + romName + " kind " + kind + ", game " + gameDir);

            string configFile = Path.Combine(path, "linuxloader_rgs.ini");
            WriteRgsConfig(configFile, kind, romName, resolution);

            var args = new List<string>
            {
                "-c", QuoteArg(configFile),
                "-g", QuoteArg(gameDir)
            };

            if (SystemConfig.getOptBoolean("linuxloader_test"))
                args.Add("-t");

            // linuxloader draws its own gun border and bezel
            SystemConfig["forceNoBezel"] = "1";

            return new ProcessStartInfo()
            {
                FileName = exe,
                Arguments = string.Join(" ", args),
                WorkingDirectory = gameDir,
            };
        }

        private void WriteRgsConfig(string configFile, string kind, string romName, ScreenResolution resolution)
        {
            string flat = Regex.Replace(romName.ToLowerInvariant(), "[^a-z]", "");

            int screenWidth = resolution == null ? System.Windows.Forms.Screen.PrimaryScreen.Bounds.Width : resolution.Width;
            int screenHeight = resolution == null ? System.Windows.Forms.Screen.PrimaryScreen.Bounds.Height : resolution.Height;
            bool verticalScreen = screenHeight > screenWidth;

            var display = new List<KeyValuePair<string, string>>();
            Action<string, string> setDisplay = (k, v) =>
            {
                display.RemoveAll(e => e.Key == k);
                display.Add(new KeyValuePair<string, string>(k, v));
            };

            setDisplay("FULLSCREEN", ShouldRunFullscreen() ? "1" : "0");

            // Without WIDTH and HEIGHT: the screen's resolution in full screen.
            if (resolution != null)
            {
                setDisplay("WIDTH", resolution.Width.ToString());
                setDisplay("HEIGHT", resolution.Height.ToString());
            }

            // Rockin' Bowl-O-Rama: its own 640x480, scaled to the screen.
            if (kind == "bowl")
            {
                setDisplay("WIDTH", "640");
                setDisplay("HEIGHT", "480");
                setDisplay("FULLSCREEN", "1");
            }

            // Off: the games made for a 4:3 monitor stretched to the screen.
            setDisplay("KEEP_ASPECT_RATIO", SystemConfig["keep_aspect_ratio"] == "off" ? "0" : "1");

            // The vertical games as drawn, for a monitor on its side: by the option, or on a
            // vertical screen. The game's bezel.png around them otherwise (never on a vertical screen).
            setDisplay("ROTATE_VERTICAL", SystemConfig.getOptBoolean("linuxloader_rotate") || verticalScreen ? "1" : "0");
            setDisplay("BEZEL_ENABLED", SystemConfig["linuxloader_bezel"] == "0" || verticalScreen ? "0" : "-1");

            // Gun border: the system's lightgun border options. AUTO: drawn in the light gun
            // games when a Sinden is plugged in.
            string borderMode = SystemConfig.isOptSet("controllers.guns.bordersmode") ? SystemConfig["controllers.guns.bordersmode"] : "auto";
            if (SystemConfig.isOptSet("bordersmode") && SystemConfig["bordersmode"] != "auto")
                borderMode = SystemConfig["bordersmode"];
            setDisplay("BORDER_ENABLED", borderMode == "hidden" ? "0" : borderMode == "force" ? "1" : "AUTO");

            string borderSize = SystemConfig.isOptSet("controllers.guns.borderssize") ? SystemConfig["controllers.guns.borderssize"] : "medium";
            setDisplay("WHITE_BORDER_PERCENTAGE", borderSize == "thin" ? "1" : "2");
            setDisplay("BLACK_BORDER_PERCENTAGE", borderSize == "big" ? "1" : "0");

            var conf = new List<KeyValuePair<string, List<KeyValuePair<string, string>>>>();
            conf.Add(new KeyValuePair<string, List<KeyValuePair<string, string>>>("Display", display));

            conf.Add(Section("CrossHairs", "ENABLE_CROSSHAIRS", SystemConfig.getOptBoolean("linuxloader_crosshair") ? "1" : "0"));

            // Guns: each read on its own (Windows Raw Input), P1 and P2 by device name.
            var input = new List<KeyValuePair<string, string>>();
            bool gunGame = _gunKinds.Contains(kind) || kind == "wof" || flat.Contains("nerf");
            bool rawGuns = SystemConfig.isOptSet("use_guns") ? SystemConfig.getOptBoolean("use_guns") : gunGame && RawLightgun.GetUsableLightGunCount() > 0;
            if (rawGuns)
            {
                input.Add(new KeyValuePair<string, string>("ENABLE_RAW_GUNS", "1"));

                var guns = RawLightgun.GetRawLightguns();
                if (guns.Any(g => g.Type == RawLighGunType.SindenLightgun))
                {
                    // the Sinden guns aim as absolute mice through Lightgun.exe
                    Guns.StartSindenSoftware();
                }

                if (SystemConfig.getOptBoolean("gun_index_revert") && guns.Length > 1)
                    guns = new[] { guns[1], guns[0] }.Concat(guns.Skip(2)).ToArray();

                var names = RawGunNames(guns.Take(2).ToArray());
                for (int i = 0; i < names.Count; i++)
                {
                    input.Add(new KeyValuePair<string, string>("PLAYER_" + (i + 1) + "_GUN", names[i]));
                    SimpleLogger.Instance.Info("[GUNS] linuxloader: player " + (i + 1) + " gun " + names[i]);
                }
            }
            else
                input.Add(new KeyValuePair<string, string>("ENABLE_RAW_GUNS", "0"));

            conf.Add(new KeyValuePair<string, List<KeyValuePair<string, string>>>("Input", input));

            var sound = new List<KeyValuePair<string, string>>();
            if (SystemConfig.isOptSet("linuxloader_volume") && !string.IsNullOrEmpty(SystemConfig["linuxloader_volume"]))
                sound.Add(new KeyValuePair<string, string>("VOLUME", SystemConfig["linuxloader_volume"]));
            sound.Add(new KeyValuePair<string, string>("SURROUND", SystemConfig.getOptBoolean("linuxloader_surround") ? "1" : "0"));
            conf.Add(new KeyValuePair<string, List<KeyValuePair<string, string>>>("Sound", sound));

            // Nitro Trucks: the linked cabinet's number (each machine on the LAN its own one, 1..8)
            string cabinet = SystemConfig["linuxloader_cabinet"];
            int cabinetNumber;
            if (kind == "nitrotrucks" && int.TryParse(cabinet, out cabinetNumber) && cabinetNumber >= 1 && cabinetNumber <= 8)
                conf.Add(Section("Network", "CABINET_NUMBER", cabinet));

            conf.Add(Section("System", "DEBUG_MSGS", SystemConfig.getOptBoolean("linuxloader_debug") ? "1" : "0"));

            var sb = new StringBuilder();
            foreach (var section in conf)
            {
                sb.AppendLine("[" + section.Key + "]");
                foreach (var value in section.Value)
                    sb.AppendLine(value.Key + "=" + value.Value);
                sb.AppendLine();
            }

            try
            {
                File.WriteAllText(configFile, sb.ToString());
                SimpleLogger.Instance.Info("[Generator] linuxloader settings " + configFile + ":\r\n" + sb.ToString());
            }
            catch (Exception ex)
            {
                SimpleLogger.Instance.Error("[Generator] linuxloader: unable to write " + configFile + ": " + ex.Message);
            }
        }

        // A path as one argument: a trailing backslash doubled ("Z:\\" is Z:\, the root of a mounted image)
        private static string QuoteArg(string path)
        {
            return "\"" + (path.EndsWith("\\") ? path + "\\" : path) + "\"";
        }

        private static KeyValuePair<string, List<KeyValuePair<string, string>>> Section(string name, string key, string value)
        {
            return new KeyValuePair<string, List<KeyValuePair<string, string>>>(name, new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>(key, value) });
        }

        // A part of each gun's raw input device name, as linuxloader matches it (case aside):
        // VID_xxxx&PID_yyyy when the guns are different models, the whole name (it holds the
        // USB port) for identical ones.
        private static List<string> RawGunNames(RawLightgun[] guns)
        {
            var ids = guns.Select(g =>
            {
                var m = Regex.Match(g.DevicePath ?? "", "VID_[0-9A-F]{4}&PID_[0-9A-F]{4}", RegexOptions.IgnoreCase);
                return m.Success ? m.Value.ToUpperInvariant() : null;
            }).ToList();

            bool distinct = ids.All(id => id != null) && ids.Distinct().Count() == ids.Count;

            var ret = new List<string>();
            for (int i = 0; i < guns.Length; i++)
            {
                string name = distinct ? ids[i] : guns[i].DevicePath;
                if (!string.IsNullOrEmpty(name))
                    ret.Add(name);
            }
            return ret;
        }

        // The directory linuxloader runs: the dump's layouts (from the RGS Batocera generator).
        private static string RgsGameDir(string gameDir)
        {
            Func<string, bool> isFile = rel => File.Exists(Path.Combine(gameDir, rel));

            // Games kept in the cabinet's layout (Pink Panther, Ghostbusters): pm\, the cabinet's /pm.
            if (!isFile("game") && isFile(Path.Combine("pm", "game")))
                gameDir = Path.Combine(gameDir, "pm");

            // America's Army (Global VR) runs from its System\ directory.
            if (isFile(Path.Combine("System", "armyops-bin")))
                gameDir = Path.Combine(gameDir, "System");

            // The Act (Cecropia): the cabinet's ~/dist/decaf, started in bin\.
            if (isFile(Path.Combine("decaf", "bin", "decaf_Linux")))
                gameDir = Path.Combine(gameDir, "decaf", "bin");

            // Speed Driver: game\ (sdlinux). Speed Driver 3/4, Speed Rider, Power Truck: game\.
            if (isFile(Path.Combine("game", "sdlinux")) || new[] { "sd3", "olympus", "SR", "pt" }.Any(e => isFile(Path.Combine("game", e))))
                gameDir = Path.Combine(gameDir, "game");
            // Speed Rider's disk dump: bin_linux\ beside data\, rewrite\ and lib\.
            else if (isFile(Path.Combine("bin_linux", "SR")))
                gameDir = Path.Combine(gameDir, "bin_linux");
            // IGS: Percussion Master 2008, Rock Fever 5, MuziBox, Fish Hunter, Ocean Party, Demon Hunter, Scratch.
            else if (new[] { "PM2008v2", "RF5v2", "mb", "FHSKLv2-8p", "OceanParty", "zombie", "SWIN" }.Any(e => isFile(Path.Combine("game", e))))
                gameDir = Path.Combine(gameDir, "game");
            // Percussion Master 3, Hero of Robots: game\exe.
            else if (new[] { "pm3", "child_linux" }.Any(e => isFile(Path.Combine("game", "exe", e))))
                gameDir = Path.Combine(gameDir, "game", "exe");
            // Speed Rider 2: game\bin_linux beside ..\data.
            else if (isFile(Path.Combine("game", "bin_linux", "speedrider2")))
                gameDir = Path.Combine(gameDir, "game", "bin_linux");

            // Gaelco: Ring Riders' and Tuning Race's salidas on the cabinet's disk.
            foreach (var salidas in new[] { @"home\joc2001\joc2003\salidas", @"home\joc2001\joc2004\salidas" })
            {
                if (isFile(Path.Combine(salidas, "gameport")) || isFile(Path.Combine(salidas, "car")))
                {
                    gameDir = Path.Combine(gameDir, salidas);
                    break;
                }
            }

            return gameDir;
        }

        // The game's kind from its rom name (the RGS Batocera generator's _game_kind).
        private static string RgsGameKind(string romName)
        {
            string name = romName.ToLowerInvariant();
            string flat = Regex.Replace(name, "[^a-z]", "");
            string flatNum = Regex.Replace(name, "[^a-z0-9]", "");

            if (name.Contains("halo")) return "halo";
            if (flat.Contains("theact")) return "theact";
            if (flat.Contains("goldcaptain")) return "goldcaptain";
            if (flat.Contains("piraterevenge")) return "piraterevenge";
            if (new[] { "percussionmaster", "rockfever", "muzibox", "fishhunter", "oceanparty", "demonhunter", "heroofrobots",
                        "wedancing", "pandafamily", "eztouch", "iqparadise", "iqnet", "vibraphone" }.Any(k => flat.Contains(k)) || flat.StartsWith("scratch"))
                return "igsown";
            if (Regex.IsMatch(flatNum, "speeddriver[234]") || flat.Contains("powertruck")) return "speeddriver234";
            if (flat.Contains("speedrider")) return "speedrider";
            if (flat.Contains("speeddriver")) return "speeddriver";
            if (flat.Contains("bowlorama")) return "bowl";
            if (flat.Contains("gogostrike")) return "gogostrike";
            if (flat.Contains("orangecountychoppers") || flat.Contains("occpinball")) return "occpinball";
            if (flat.Contains("skycurser")) return "skycurser";
            if (flat.Contains("templerun")) return "templerun";
            if (flat.Contains("seawolf")) return "seawolf";
            if (flat.Contains("tokyocop") || flat.Contains("ringriders") || flat.Contains("ringraiders") || flat.Contains("tuningrace")) return "gaelco";
            if (name.Contains("teenage mutant ninja turtles") || name.Contains("tmnt")) return "tmnt";
            if (flat.Contains("contestofchampions") || flat.Contains("mcoc")) return "mcoc";
            if (flat.Contains("ghostbusters")) return "ghostbusters";
            if (flat.Contains("spaceinvadersfrenzy")) return "gun";
            if (flat.Contains("worldslargestpacman")) return "joystick";
            if (name.Contains("centipede")) return "centipede";
            if (name.Contains("minecraft")) return "minecraft";
            if (flat.Contains("nitrotrucks")) return "nitrotrucks";
            if (name.Contains("cruis")) return "driving";
            if (flat.Contains("superbikes")) return "driving";
            if (flat.Contains("motogp")) return "motogp";
            if (flat.Contains("senjonokizuna") || (flat.Contains("gundam") && (flat.Contains("bonds") || flat.Contains("kizuna")))) return "gundam";
            if (Regex.IsMatch(flatNum, "(maximumtune|wmmt|wmn)[45]")) return "wmmt4";
            if (name.Contains("wangan") || name.Contains("maximum tune")) return "driving";
            if (name.Contains("nirin")) return "bike";
            if (flat.Contains("deadheatriders") || flat.Contains("dhriders")) return "dhriders";
            if (flat.Contains("deadheat") || flat.Contains("maximumheat")) return "deadheat";
            if (flat.Contains("tanktanktank")) return "tank";
            if (flat.Contains("counterstrike") || flat.Contains("csneo")) return "csneo";
            if (flat.Contains("doodlejump")) return "doodlejump";
            if (flat.Contains("dealornodeal") || flat.Contains("dealornotdeal")) return "dond";
            if (name.Contains("galaga") || name.Contains("pac") || name.Contains("panther")) return "joystick";
            if (name.Contains("fortune")) return "wof";
            return "gun";
        }
    }
}
