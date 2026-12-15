// MicPulse installer: per-user, no admin rights. The same exe is the uninstaller (/uninstall).
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("MicPulse Setup")]
[assembly: AssemblyProduct("MicPulse")]
[assembly: AssemblyVersion("1.3.0.0")]

static class Setup
{
    const string Name = "MicPulse";
    const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\MicPulse";
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    static readonly bool Ar = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ar";
    static string T(string en, string ar) { return Ar ? ar : en; }
    static readonly MessageBoxOptions Rtl = Ar ? MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign : 0;

    static string InstallDir
    {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", Name); }
    }
    static string Shortcut
    {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), Name + ".lnk"); }
    }

    [STAThread]
    static int Main(string[] args)
    {
        bool silent = Array.IndexOf(args, "/S") >= 0;
        try
        {
            if (Array.IndexOf(args, "/uninstall") >= 0) return Uninstall(silent);
            return Install(silent);
        }
        catch (Exception e)
        {
            if (!silent) MessageBox.Show(e.Message, Name, MessageBoxButtons.OK, MessageBoxIcon.Error, MessageBoxDefaultButton.Button1, Rtl);
            return 1;
        }
    }

    static void StopApp()
    {
        foreach (var p in Process.GetProcessesByName(Name)) { try { p.Kill(); p.WaitForExit(3000); } catch (Exception) { } }
    }

    static int Install(bool silent)
    {
        string version = Assembly.GetExecutingAssembly().GetName().Version.ToString(3);
        bool startup = false;
        if (!silent)
        {
            if (MessageBox.Show(T("Install MicPulse " + version + "?\n\nBattery, noise cancellation and disconnect alerts for the Lark A1 mic.\nUnofficial app, not affiliated with Hollyland.",
                    "تثبيت MicPulse " + version + "؟\n\nبطارية وعزل ضوضاء وتنبيه فصل لميك Lark A1.\nتطبيق غير رسمي وغير تابع لشركة Hollyland."),
                    Name + " Setup", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button1, Rtl) != DialogResult.Yes) return 2;
            startup = MessageBox.Show(T("Start MicPulse with Windows? It will sit in the tray and warn you if a mic drops out.",
                    "تشغيل MicPulse مع الويندوز؟ هيفضل جنب الساعة وينبهك لو المايك فصل."),
                    Name + " Setup", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button1, Rtl) == DialogResult.Yes;
        }
        StopApp();
        Directory.CreateDirectory(InstallDir);
        string exe = Path.Combine(InstallDir, Name + ".exe");
        using (var src = Assembly.GetExecutingAssembly().GetManifestResourceStream("MicPulse.exe"))
        using (var dst = File.Create(exe)) src.CopyTo(dst);
        string uninstaller = Path.Combine(InstallDir, "Uninstall.exe");
        File.Copy(Assembly.GetExecutingAssembly().Location, uninstaller, true);

        object shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        object link = shell.GetType().InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { Shortcut });
        Type lt = link.GetType();
        lt.InvokeMember("TargetPath", BindingFlags.SetProperty, null, link, new object[] { exe });
        lt.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, link, new object[] { InstallDir });
        lt.InvokeMember("Description", BindingFlags.SetProperty, null, link, new object[] { "MicPulse" });
        lt.InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);

        using (var k = Registry.CurrentUser.CreateSubKey(UninstallKey))
        {
            k.SetValue("DisplayName", Name);
            k.SetValue("DisplayVersion", version);
            k.SetValue("Publisher", "Mohamed Mahmoud");
            k.SetValue("DisplayIcon", exe);
            k.SetValue("InstallLocation", InstallDir);
            k.SetValue("UninstallString", "\"" + uninstaller + "\" /uninstall");
            k.SetValue("URLInfoAbout", "https://github.com/Thesnak/micpulse");
            k.SetValue("NoModify", 1); k.SetValue("NoRepair", 1);
            k.SetValue("EstimatedSize", (int)((new FileInfo(exe).Length + new FileInfo(uninstaller).Length) / 1024));
        }
        using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
        {
            if (startup) k.SetValue(Name, "\"" + exe + "\" --background");
            else if (silent) { /* keep an existing choice on silent upgrades */ }
            else k.DeleteValue(Name, false);
        }

        Process.Start(exe);
        return 0;
    }

    static int Uninstall(bool silent)
    {
        if (!silent && MessageBox.Show(T("Remove MicPulse?", "إزالة MicPulse؟"), Name, MessageBoxButtons.YesNo,
                MessageBoxIcon.Question, MessageBoxDefaultButton.Button1, Rtl) != DialogResult.Yes) return 2;
        StopApp();
        using (var k = Registry.CurrentUser.OpenSubKey(RunKey, true)) { if (k != null) k.DeleteValue(Name, false); }
        Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false);
        if (File.Exists(Shortcut)) File.Delete(Shortcut);
        string data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Name);
        if (Directory.Exists(data)) Directory.Delete(data, true);
        // This exe lives in the folder being removed, so let a helper delete it once we exit.
        Process.Start(new ProcessStartInfo("cmd.exe", "/c ping 127.0.0.1 -n 3 >nul & rmdir /s /q \"" + InstallDir + "\"")
            { CreateNoWindow = true, UseShellExecute = false, WindowStyle = ProcessWindowStyle.Hidden });
        return 0;
    }
}
