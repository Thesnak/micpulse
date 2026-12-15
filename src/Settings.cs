// User preferences, stored as key=value lines in %LOCALAPPDATA%\MicPulse\settings.txt.
using System;
using System.IO;

namespace MicPulse
{
    static class Settings
    {
        static readonly string FilePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MicPulse", "settings.txt");

        public static bool Persist = true;
        public static int Low = 25;          // first warning, percent
        public static int Critical = 10;     // second, louder warning
        public static bool Sound = true;
        public static bool AudioWarn = false;   // opt-in: warn about clipping and long silence
        public static int RangeHours = 8;    // battery graph: 1, 8 or 24

        public static void Load()
        {
            try
            {
                foreach (string line in File.ReadAllLines(FilePath))
                {
                    int eq = line.IndexOf('=');
                    int v;
                    if (eq < 0 || !int.TryParse(line.Substring(eq + 1), out v)) continue;
                    switch (line.Substring(0, eq))
                    {
                        case "low": Low = v; break;
                        case "critical": Critical = v; break;
                        case "sound": Sound = v != 0; break;
                        case "audiowarn": AudioWarn = v != 0; break;
                        case "range": RangeHours = v; break;
                    }
                }
            }
            catch (IOException) { }
            Low = Math.Max(10, Math.Min(50, Low));
            Critical = Math.Max(5, Math.Min(Low - 5, Critical));
            if (RangeHours != 1 && RangeHours != 24) RangeHours = 8;
        }

        public static void Save()
        {
            if (!Persist) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                File.WriteAllLines(FilePath, new[] { "low=" + Low, "critical=" + Critical, "sound=" + (Sound ? 1 : 0), "audiowarn=" + (AudioWarn ? 1 : 0), "range=" + RangeHours });
            }
            catch (IOException) { }
        }
    }
}
