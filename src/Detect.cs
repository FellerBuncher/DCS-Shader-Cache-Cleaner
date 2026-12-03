using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace DcsShaderCacheCleaner
{
    class DcsInstall
    {
        public string Name;
        public string Path;
        public string Version;
        public DateTime? UpdatedAt;   // when the files of this version were written
    }

    class GpuInfo
    {
        public string Name;
        public string RawVersion;
        public DateTime? InstalledAt; // when this driver was put in the Windows driver store

        public bool IsNvidia { get { return Name.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0; } }

        public string DisplayVersion { get { return Detect.FriendlyDriverVersion(Name, RawVersion); } }
    }

    class CacheInfo
    {
        public string Path;
        public bool Exists;
        public long Files;
        public long Bytes;
        public DateTime? Oldest;      // oldest LastWriteTime of the cache files
    }

    static class Detect
    {
        static readonly Guid SavedGamesId = new Guid("4C5C32FF-BB9D-43b0-B5B4-2D72E54EAAA4");

        [DllImport("shell32.dll")]
        static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid rfid, uint flags, IntPtr token, out IntPtr path);

        public static readonly string[] CacheFolders = { "fxo", "metashaders2" };

        /// <summary>The Windows "Saved Games" known folder of the current user (works when it was moved).</summary>
        public static string SavedGames()
        {
            try
            {
                IntPtr p;
                if (SHGetKnownFolderPath(SavedGamesId, 0, IntPtr.Zero, out p) == 0)
                {
                    string s = Marshal.PtrToStringUni(p);
                    Marshal.FreeCoTaskMem(p);
                    if (!string.IsNullOrEmpty(s)) return s;
                }
            }
            catch { }
            return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Saved Games");
        }

        /// <summary>DCS profile folders in Saved Games: DCS, DCS.openbeta, DCS.server, ...</summary>
        public static List<string> Profiles(string savedGames)
        {
            var list = new List<string>();
            if (string.IsNullOrEmpty(savedGames) || !Directory.Exists(savedGames)) return list;
            string[] dirs;
            try { dirs = Directory.GetDirectories(savedGames); } catch { return list; }
            foreach (var d in dirs)
            {
                string n = System.IO.Path.GetFileName(d);
                if (!n.StartsWith("DCS", StringComparison.OrdinalIgnoreCase)) continue;
                bool hasCache = CacheFolders.Any(c => Directory.Exists(System.IO.Path.Combine(d, c)));
                bool looksLikeProfile = Directory.Exists(System.IO.Path.Combine(d, "Config"))
                    && (n.Equals("DCS", StringComparison.OrdinalIgnoreCase) || n.StartsWith("DCS.", StringComparison.OrdinalIgnoreCase));
                if (hasCache || looksLikeProfile) list.Add(d);
            }
            return list
                .OrderBy(d => System.IO.Path.GetFileName(d).Equals("DCS", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                .ThenBy(d => d, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        public static CacheInfo Measure(string path)
        {
            var ci = new CacheInfo { Path = path };
            if (!Directory.Exists(path)) return ci;
            ci.Exists = true;
            try
            {
                foreach (var f in new DirectoryInfo(path).EnumerateFiles("*", SearchOption.AllDirectories))
                {
                    ci.Files++;
                    try { ci.Bytes += f.Length; } catch { }
                    try { var t = f.LastWriteTime; if (ci.Oldest == null || t < ci.Oldest.Value) ci.Oldest = t; } catch { }
                }
            }
            catch { }
            return ci;
        }

        // ---------- DCS installations ----------

        public static List<DcsInstall> DcsInstalls(IEnumerable<string> profiles)
        {
            var list = new List<DcsInstall>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            var roots = new List<RegistryKey>();
            try { roots.Add(Registry.CurrentUser); } catch { }
            try { roots.Add(RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64)); } catch { }
            try { roots.Add(RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32)); } catch { }

            foreach (var root in roots)
            {
                try
                {
                    using (var ed = root.OpenSubKey(@"Software\Eagle Dynamics"))
                    {
                        if (ed == null) continue;
                        foreach (var sub in ed.GetSubKeyNames())
                        {
                            using (var k = ed.OpenSubKey(sub))
                            {
                                if (k == null) continue;
                                var p = k.GetValue("Path") as string;
                                AddInstall(list, seen, sub, p);
                            }
                        }
                    }
                }
                catch { }
            }

            // Steam version
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"))
                {
                    var steam = k == null ? null : k.GetValue("SteamPath") as string;
                    if (!string.IsNullOrEmpty(steam))
                    {
                        steam = steam.Replace('/', '\\');
                        var libs = new List<string> { steam };
                        var vdf = System.IO.Path.Combine(steam, @"steamapps\libraryfolders.vdf");
                        if (File.Exists(vdf))
                        {
                            foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                                libs.Add(m.Groups[1].Value.Replace(@"\\", @"\"));
                        }
                        foreach (var lib in libs)
                            AddInstall(list, seen, "DCS World (Steam)", System.IO.Path.Combine(lib, @"steamapps\common\DCSWorld"));
                    }
                }
            }
            catch { }

            // Fallback: version from the DCS log in Saved Games
            if (list.Count == 0)
            {
                foreach (var prof in profiles)
                {
                    var v = VersionFromLog(System.IO.Path.Combine(prof, @"Logs\dcs.log"));
                    if (v != null)
                        list.Add(new DcsInstall { Name = "DCS World (" + System.IO.Path.GetFileName(prof) + ")", Path = prof, Version = v });
                }
            }
            return list;
        }

        static void AddInstall(List<DcsInstall> list, HashSet<string> seen, string name, string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                if (!Directory.Exists(path)) return;
                string full = System.IO.Path.GetFullPath(path).TrimEnd('\\');
                if (!seen.Add(full)) return;
                string v = ReadVersion(full);
                if (v == null) return;
                list.Add(new DcsInstall { Name = name, Path = full, Version = v, UpdatedAt = UpdateTime(full) });
            }
            catch { }
        }

        static string ReadVersion(string dir)
        {
            try
            {
                var cfg = System.IO.Path.Combine(dir, "autoupdate.cfg");
                if (File.Exists(cfg))
                {
                    var m = Regex.Match(File.ReadAllText(cfg), "\"version\"\\s*:\\s*\"([^\"]+)\"");
                    if (m.Success) return m.Groups[1].Value.Trim();
                }
            }
            catch { }
            foreach (var exe in new[] { @"bin-mt\DCS.exe", @"bin\DCS.exe" })
            {
                try
                {
                    var p = System.IO.Path.Combine(dir, exe);
                    if (File.Exists(p))
                    {
                        var fv = FileVersionInfo.GetVersionInfo(p).FileVersion;
                        if (!string.IsNullOrEmpty(fv)) return fv.Replace(',', '.').Replace(" ", "");
                    }
                }
                catch { }
            }
            return null;
        }

        /// <summary>The DCS updater rewrites autoupdate.cfg and DCS.exe on every update.</summary>
        static DateTime? UpdateTime(string dir)
        {
            DateTime? best = null;
            foreach (var f in new[] { "autoupdate.cfg", @"bin-mt\DCS.exe", @"bin\DCS.exe" })
            {
                try
                {
                    var p = System.IO.Path.Combine(dir, f);
                    if (!File.Exists(p)) continue;
                    var t = File.GetLastWriteTime(p);
                    if (best == null || t > best.Value) best = t;
                }
                catch { }
            }
            return best;
        }

        static string VersionFromLog(string log)
        {
            try
            {
                if (!File.Exists(log)) return null;
                using (var fs = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var sr = new StreamReader(fs))
                {
                    for (int i = 0; i < 300; i++)
                    {
                        var line = sr.ReadLine();
                        if (line == null) break;
                        var m = Regex.Match(line, @"DCS/(\d+(?:\.\d+)+)");
                        if (m.Success) return m.Groups[1].Value;
                    }
                }
            }
            catch { }
            return null;
        }

        // ---------- Graphics driver ----------

        public static List<GpuInfo> Gpus()
        {
            var physical = new List<GpuInfo>();
            var other = new List<GpuInfo>();
            try
            {
                using (var s = new ManagementObjectSearcher("SELECT Name, DriverVersion, PNPDeviceID, InstalledDisplayDrivers FROM Win32_VideoController"))
                {
                    foreach (ManagementObject mo in s.Get())
                    {
                        var name = Convert.ToString(mo["Name"]);
                        var ver = Convert.ToString(mo["DriverVersion"]);
                        var pnp = Convert.ToString(mo["PNPDeviceID"]);
                        if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(ver)) continue;
                        var g = new GpuInfo { Name = name.Trim(), RawVersion = ver.Trim() };
                        g.InstalledAt = DriverInstallTime(Convert.ToString(mo["InstalledDisplayDrivers"]));
                        if (pnp != null && pnp.StartsWith(@"PCI\", StringComparison.OrdinalIgnoreCase)) physical.Add(g); else other.Add(g);
                    }
                }
            }
            catch { }
            var src = physical.Count > 0 ? physical : other;
            // one entry per model + driver (SLI / identical cards)
            return src.GroupBy(g => g.Name + "|" + g.RawVersion).Select(x => x.First())
                      .OrderBy(g => g.IsNvidia ? 0 : 1).ToList();
        }

        /// <summary>
        /// Windows copies every installed driver into a new DriverStore\FileRepository folder,
        /// so that folder's creation time is the install time (the file dates are the build date).
        /// </summary>
        static DateTime? DriverInstallTime(string installedDrivers)
        {
            if (string.IsNullOrEmpty(installedDrivers)) return null;
            foreach (var part in installedDrivers.Split(','))
            {
                try
                {
                    var file = part.Trim();
                    if (file.Length == 0) continue;
                    var dir = System.IO.Path.GetDirectoryName(file);
                    if (dir != null && dir.IndexOf(@"\DriverStore\", StringComparison.OrdinalIgnoreCase) >= 0 && Directory.Exists(dir))
                        return Directory.GetCreationTime(dir);
                    if (File.Exists(file)) return File.GetCreationTime(file);
                }
                catch { }
            }
            return null;
        }

        /// <summary>NVIDIA: Windows version 32.0.16.2140 -> driver 621.40. Others: unchanged.</summary>
        public static string FriendlyDriverVersion(string name, string raw)
        {
            if (string.IsNullOrEmpty(raw)) return raw;
            if (name != null && name.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                var digits = raw.Replace(".", "");
                if (digits.Length >= 5 && digits.All(char.IsDigit))
                {
                    var last = digits.Substring(digits.Length - 5);
                    return last.Substring(0, 3).TrimStart('0') + "." + last.Substring(3);
                }
            }
            return raw;
        }

        public static bool DcsRunning()
        {
            foreach (var n in new[] { "DCS", "DCS_server" })
            {
                try
                {
                    var p = Process.GetProcessesByName(n);
                    bool any = p.Length > 0;
                    foreach (var x in p) x.Dispose();
                    if (any) return true;
                }
                catch { }
            }
            return false;
        }
    }

    /// <summary>Small key=value store in %APPDATA%.</summary>
    static class State
    {
        static string Dir { get { return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DCS Shader Cache Cleaner"); } }
        static string FilePath { get { return System.IO.Path.Combine(Dir, "state.ini"); } }

        public static Dictionary<string, string> Load()
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (File.Exists(FilePath))
                    foreach (var line in File.ReadAllLines(FilePath))
                    {
                        int i = line.IndexOf('=');
                        if (i > 0) d[line.Substring(0, i).Trim()] = line.Substring(i + 1);
                    }
            }
            catch { }
            return d;
        }

        public static void Save(Dictionary<string, string> d)
        {
            try
            {
                Directory.CreateDirectory(Dir);
                File.WriteAllLines(FilePath, d.Select(kv => kv.Key + "=" + (kv.Value ?? "").Replace("\r", "").Replace("\n", " ")));
            }
            catch { }
        }

        public static string Get(Dictionary<string, string> d, string key)
        {
            string v;
            return d.TryGetValue(key, out v) ? v : null;
        }

        // A list of name/version pairs stored in one line.
        public static string Encode(IEnumerable<KeyValuePair<string, string>> items)
        {
            return string.Join(";;", items.Select(kv => kv.Key + "==" + kv.Value));
        }

        public static Dictionary<string, string> Decode(string s)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(s)) return d;
            foreach (var part in s.Split(new[] { ";;" }, StringSplitOptions.RemoveEmptyEntries))
            {
                int i = part.IndexOf("==", StringComparison.Ordinal);
                if (i > 0) d[part.Substring(0, i)] = part.Substring(i + 2);
            }
            return d;
        }
    }
}
