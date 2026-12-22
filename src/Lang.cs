using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace ModbusScanner
{
    // Interface language. The code holds the English texts; Lang.T returns the Romanian one from Lang.Ro.cs when needed.
    // The language is chosen once, before the first window, and changes after a restart.
    static class Lang
    {
        public const string Setting = "ui.lang";
        public static string Chosen;                         // saved in the settings; used at the next start
        static Dictionary<string, string> ro;                // null = English
        public static string Code { get { return ro != null ? "ro" : "en"; } }

        // settings file → what the user chose; without a choice: Romanian for those who already used the application
        // (it was only in Romanian until 1.20) and on a Romanian Windows, English for everybody else
        public static void Init(string settingsFile)
        {
            string code = Environment.GetEnvironmentVariable("BMS_LANG");
            if (string.IsNullOrEmpty(code))
                try
                {
                    if (File.Exists(settingsFile))
                    {
                        code = "ro";
                        foreach (var line in File.ReadAllLines(settingsFile))
                            if (line.StartsWith(Setting + "=", StringComparison.Ordinal)) code = line.Substring(Setting.Length + 1).Trim();
                    }
                }
                catch { }
            if (string.IsNullOrEmpty(code)) code = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            Use(code);
        }

        public static void Use(string code)
        {
            Chosen = code == "ro" ? "ro" : "en";
            if (code != "ro") { ro = null; return; }
            var d = new Dictionary<string, string>(LangRo.Pairs.Length / 2, StringComparer.Ordinal);
            for (int i = 0; i + 1 < LangRo.Pairs.Length; i += 2) d[LangRo.Pairs[i]] = LangRo.Pairs[i + 1];
            ro = d;
        }

        public static string T(string en)
        {
            string s;
            if (ro != null) return ro.TryGetValue(en, out s) ? s : Plain(en);
            return Plain(en);
        }

        static string Plain(string en)
        {
            int i = en.LastIndexOf("##", StringComparison.Ordinal);
            return i < 0 ? en : en.Substring(0, i);
        }
    }
}
