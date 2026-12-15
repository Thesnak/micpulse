// Light/dark theme: the dark palette is written into the XAML, and the light one is
// swapped in by colour when Windows is set to light mode (or with --light for screenshots).
using System;
using Microsoft.Win32;

namespace MicPulse
{
    static class Theme
    {
        public static bool Light;

        public static bool WindowsPrefersLight()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                    return k != null && Convert.ToInt32(k.GetValue("AppsUseLightTheme", 0)) == 1;
            }
            catch (Exception) { return false; }
        }

        static readonly string[,] Map = {
            { "#050B20", "#EEF3FC" }, { "#081537", "#E6EDFA" }, { "#0B1F52", "#DCE6F8" }, { "#CC060C22", "#F0E9F0FC" },
            { "#13275C", "#E1EAFB" }, { "#14224F", "#E1EAFB" }, { "#2A438D", "#AFC2E8" }, { "#13224F", "#CBD8F1" },
            { "#EAF0FF", "#12204A" }, { "#8FA3CC", "#52628A" }, { "#6B7FAE", "#667799" },
            { "#15265A", "#FFFFFF" }, { "#15264F", "#FFFFFF" }, { "#122556", "#F6F9FF" }, { "#0E1B3F", "#F2F6FE" }, { "#0B1736", "#EDF2FC" },
            { "#1D3573", "#BCCDEE" }, { "#2A3F7A", "#B2C4E8" }, { "#0F2F2C", "#D9F5EC" }
        };

        public static string Apply(string xaml)
        {
            if (!Light) return xaml;
            for (int i = 0; i < Map.GetLength(0); i++) xaml = xaml.Replace("\"" + Map[i, 0] + "\"", "\"" + Map[i, 1] + "\"");
            return xaml;
        }
    }
}
