using System;
using System.IO;

namespace W0ltSpecs
{
    public enum AppLanguage
    {
        Turkish,
        English
    }

    public enum AppTheme
    {
        Dark,
        Light
    }

    public class AppSettings
    {
        public AppLanguage Language { get; set; }
        public AppTheme Theme { get; set; }

        public AppSettings()
        {
            Language = AppLanguage.Turkish;
            Theme = AppTheme.Dark;
        }

        private static string GetSettingsPath()
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "W0ltSpecs");
            if (!Directory.Exists(dir))
            {
                try { Directory.CreateDirectory(dir); } catch { }
            }
            return Path.Combine(dir, "settings.cfg");
        }

        public static AppSettings Load()
        {
            var s = new AppSettings();
            try
            {
                string path = GetSettingsPath();
                if (!File.Exists(path)) return s;
                foreach (string line in File.ReadAllLines(path))
                {
                    int idx = line.IndexOf('=');
                    if (idx <= 0) continue;
                    string k = line.Substring(0, idx).Trim();
                    string v = line.Substring(idx + 1).Trim();
                    if (k == "Language")
                    {
                        AppLanguage lang;
                        if (Enum.TryParse(v, true, out lang)) s.Language = lang;
                    }
                    else if (k == "Theme")
                    {
                        AppTheme theme;
                        if (Enum.TryParse(v, true, out theme)) s.Theme = theme;
                    }
                }
            }
            catch { }
            return s;
        }

        public void Save()
        {
            try
            {
                string path = GetSettingsPath();
                File.WriteAllLines(path, new string[]
                {
                    "Language=" + Language.ToString(),
                    "Theme=" + Theme.ToString()
                });
            }
            catch { }
        }
    }
}
