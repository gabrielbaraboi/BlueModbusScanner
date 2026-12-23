using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace ModbusScanner
{
    // 1.21: device library – ready-made register lists, kept in the “devices” folder on GitHub.
    // index.txt has one line for each file: device=file|size|sha256|vendor|model|settings|registers|source
    // Everything is copied to the PC, so it works without internet afterwards.
    class DeviceInfo
    {
        public UpdateFile File; public string Vendor, Model, Settings, Source; public int Registers;
        public string Title { get { return Vendor + " " + Model; } }

        public static List<DeviceInfo> ParseIndex(string text)
        {
            var l = new List<DeviceInfo>();
            foreach (var raw in (text ?? "").TrimStart('\uFEFF').Split('\n'))
            {
                var line = raw.Trim(); if (!line.StartsWith("device=", StringComparison.Ordinal)) continue;
                var p = line.Substring(7).Split('|'); long size; int n;
                // the name cannot contain a path; a bad line does not hide the others
                if (p.Length < 8 || !Regex.IsMatch(p[0], @"^[A-Za-z0-9][A-Za-z0-9._\-]{0,99}\.mbl$") || !Regex.IsMatch(p[2], "^[0-9a-f]{64}$")
                    || !long.TryParse(p[1], NumberStyles.None, CultureInfo.InvariantCulture, out size) || size < 1 || size > DeviceLib.MaxFile || p[4].Trim().Length == 0) continue;
                int.TryParse(p[6], out n);
                var src = p[7].Trim(); if (!src.StartsWith("https://", StringComparison.Ordinal)) src = "";   // opened with a click: only web pages
                l.Add(new DeviceInfo { File = new UpdateFile { Name = p[0], Size = size, Sha = p[2] }, Vendor = p[3].Trim(), Model = p[4].Trim(), Settings = p[5].Trim(), Registers = n, Source = src });
            }
            l.Sort((a, b) => string.Compare(a.Title, b.Title, StringComparison.CurrentCultureIgnoreCase));
            return l;
        }
    }

    static class DeviceLib
    {
        public const int MaxFile = 512 * 1024;
        internal static string Base = "https://raw.githubusercontent.com/gabrielbaraboi/BlueModbusScanner/main/devices/";
        public const string HelpPage = "https://github.com/gabrielbaraboi/BlueModbusScanner/tree/main/devices", UploadPage = "https://github.com/gabrielbaraboi/BlueModbusScanner/upload/main/devices";
        public static string Dir { get { return Path.Combine(Program.DataDir, "devices"); } }
        static string IndexPath { get { return Path.Combine(Dir, "index.txt"); } }

        // what is already on the PC
        public static List<DeviceInfo> Local()
        {
            try
            {
                if (!File.Exists(IndexPath)) return new List<DeviceInfo>();
                return DeviceInfo.ParseIndex(File.ReadAllText(IndexPath, Encoding.UTF8)).FindAll(d => Updater.Check(PathOf(d), d.File));
            }
            catch { return new List<DeviceInfo>(); }
        }

        public static string PathOf(DeviceInfo d) { return Path.Combine(Dir, d.File.Name); }

        // brings what is new or changed; returns how many files could not be brought
        public static int Sync()
        {
            var index = Updater.GetBytes(Base + "index.txt", 1024 * 1024);
            var list = DeviceInfo.ParseIndex(Encoding.UTF8.GetString(index)); int failed = 0;
            if (list.Count == 0) throw new FormatException(Lang.T("the device list is empty or damaged"));
            Directory.CreateDirectory(Dir);
            foreach (var d in list)
            {
                if (Updater.Check(PathOf(d), d.File)) continue;
                try
                {
                    var tmp = PathOf(d) + ".tmp";
                    File.WriteAllBytes(tmp, Updater.GetBytes(Base + d.File.Name, MaxFile));
                    if (!Updater.Check(tmp, d.File)) { File.Delete(tmp); failed++; continue; }
                    if (File.Exists(PathOf(d))) File.Delete(PathOf(d));
                    File.Move(tmp, PathOf(d));
                }
                catch (WebException) { failed++; if (failed > 3) throw; }
            }
            File.WriteAllBytes(IndexPath, index);
            return failed;
        }

        public static List<Tag> Registers(DeviceInfo d, byte slave, string group)
        {
            var l = TagIO.Load(PathOf(d));
            foreach (var t in l) { t.Slave = slave; t.Group = group; }
            return l;
        }

        // a file for the library: only the register definitions, without the connection, the slave ID or the group
        public static string Export(IList<Tag> tags, string vendor, string model, string settings, string source)
        {
            var copy = new List<Tag>(); foreach (var t in tags) { var c = t.CloneDef(); c.Slave = 1; c.Group = ""; c.Chart = false; c.Paused = false; copy.Add(c); }
            var text = TagIO.Serialize(copy); int nl = text.IndexOf('\n') + 1;
            Func<string, string> f = s => TagIO.Clean(s).Replace('|', '/').Trim();
            return text.Substring(0, nl) + "#Vendor\t" + f(vendor) + "\r\n#Model\t" + f(model) + "\r\n#Settings\t" + f(settings) + "\r\n#Source\t" + f(source) + "\r\n" + text.Substring(nl);
        }

        public static string FileName(string vendor, string model)
        {
            var s = Regex.Replace((vendor + "_" + model).Normalize(NormalizationForm.FormD), @"\p{Mn}", ""); s = Regex.Replace(s, "[^A-Za-z0-9.-]+", "_").Trim('_', '.');
            return (s.Length == 0 ? "device" : s.Length > 80 ? s.Substring(0, 80) : s) + ".mbl";
        }
    }
}
