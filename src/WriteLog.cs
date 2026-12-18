using System;
using System.IO;
using System.Text;
using System.Threading;

namespace ModbusScanner
{
    // Jurnalul scrierilor: fiecare scriere trimisă unui echipament, cu ora, conexiunea, adresa, valoarea,
    // registrele trimise și rezultatul. %APPDATA%\BlueModbusScanner\scrieri.log, text simplu (se deschide în Notepad,
    // coloanele sunt separate cu „ | ”, deci intră și în Excel). Peste 5 MB, fișierul vechi devine scrieri_vechi.log.
    static class WriteLog
    {
        static readonly object sync = new object();
        const long MaxBytes = 5L * 1024 * 1024;
        const string Header = "Data și ora         | Conexiune | Slave | Adresă (Modicon) | Nume = valoare | Funcție și registre trimise | Rezultat";

        public static string FilePath { get { return Path.Combine(Program.DataDir, "scrieri.log"); } }

        // words: registrele trimise (null la coil); on: starea coil-ului
        public static void Add(string conn, byte slave, Area area, int addr, string name, string value, bool multi, ushort[] words, bool on, string result)
        {
            var sb = new StringBuilder();
            sb.Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")).Append(" | ")
              .Append(string.IsNullOrEmpty(conn) ? "?" : conn).Append(" | ")
              .Append("ID ").Append(slave).Append(" | ")
              .Append(AreaInfo.Short(area)).Append(' ').Append(addr).Append(" (").Append(Ui.Modicon(area, addr)).Append(") | ")
              .Append(string.IsNullOrEmpty(name) ? "" : name + " = ").Append(value).Append(" | ")
              .Append(Function(area, multi, words, on)).Append(" | ")
              .Append(result);
            Append(sb.ToString().Replace("\r", " ").Replace("\n", " "));
        }

        public static string Function(Area area, bool multi, ushort[] words, bool on)
        {
            if (words == null) return (multi ? "FC15 " : "FC05 ") + (multi ? (on ? "1" : "0") : (on ? "FF00" : "0000"));
            var sb = new StringBuilder(words.Length == 1 && !multi ? "FC06" : "FC16");
            foreach (var w in words) sb.Append(' ').Append(w.ToString("X4"));
            return sb.ToString();
        }

        static void Append(string line)
        {
            lock (sync)
                for (int attempt = 0; attempt < 3; attempt++)
                {
                    try
                    {
                        var p = FilePath;
                        var fi = new FileInfo(p);
                        if (fi.Exists && fi.Length > MaxBytes)
                        {
                            var old = Path.Combine(Program.DataDir, "scrieri_vechi.log");
                            if (File.Exists(old)) File.Delete(old);
                            File.Move(p, old);
                        }
                        if (!File.Exists(p)) File.WriteAllText(p, Header + "\r\n", new UTF8Encoding(true));
                        File.AppendAllText(p, line + "\r\n", new UTF8Encoding(false));
                        return;
                    }
                    catch (IOException) { Thread.Sleep(40); }   // o altă fereastră scrie chiar acum
                    catch { return; }
                }
        }
    }
}
