using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace FM27InjuryEditor;

internal static class Program
{
    public const string AppName = "FM PhysioLab";

    [STAThread]
    private static int Main(string[] args)
    {
        using var mutex = new Mutex(true, "Local\\FM27InjuryEditor.SingleInstance", out bool first);
        if (!first) return 0; // already open

        ApplicationConfiguration.Initialize();
        string? dir = FindConfigDir(args);
        while (dir == null)
        {
            using var dlg = new FolderBrowserDialog
            {
                Description = "Football Manager 27 폴더를 선택하세요 (BepInEx 가 설치된 폴더).",
                UseDescriptionForTitle = true,
            };
            if (dlg.ShowDialog() != DialogResult.OK) return 1;
            dir = ConfigDirFrom(dlg.SelectedPath);
            if (dir == null)
                MessageBox.Show("선택한 폴더에서 BepInEx 를 찾지 못했습니다.\nFootball Manager 27 이 설치된 폴더(fm.exe 가 있는 곳)를 선택하세요.",
                    AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        Application.Run(new MainForm(dir));
        return 0;
    }

    /// <summary>
    /// Order: --config argument, the folders around this exe (it normally sits in the game folder),
    /// then Football Manager 27 in any Steam library.
    /// </summary>
    internal static string? FindConfigDir(string[] args)
    {
        for (int i = 0; i + 1 < args.Length; i++)
            if (args[i] == "--config" && Directory.Exists(args[i + 1])) return args[i + 1];

        var d = new DirectoryInfo(AppContext.BaseDirectory);
        for (int up = 0; up < 6 && d != null; up++, d = d.Parent)
            if (ConfigDirFrom(d.FullName) is { } c) return c;

        foreach (var game in GameFolders())
            if (ConfigDirFrom(game) is { } c) return c;
        return null;
    }

    /// <summary>Accepts the game folder, its BepInEx folder or BepInEx\config. Creates config if BepInEx exists but has not run yet.</summary>
    internal static string? ConfigDirFrom(string folder)
    {
        try
        {
            var f = new DirectoryInfo(folder);
            if (!f.Exists) return null;
            if (f.Name.Equals("config", StringComparison.OrdinalIgnoreCase) && f.Parent?.Name.Equals("BepInEx", StringComparison.OrdinalIgnoreCase) == true)
                return f.FullName;
            string bep = f.Name.Equals("BepInEx", StringComparison.OrdinalIgnoreCase) ? f.FullName : Path.Combine(f.FullName, "BepInEx");
            if (!Directory.Exists(Path.Combine(bep, "core")) && !Directory.Exists(Path.Combine(bep, "config"))) return null;
            var cfg = Path.Combine(bep, "config");
            Directory.CreateDirectory(cfg);
            return cfg;
        }
        catch { return null; }
    }

    /// <summary>Football Manager 27 folders in every Steam library found on this PC.</summary>
    internal static IEnumerable<string> GameFolders()
    {
        var steamRoots = new List<string>();
        void Add(string? p) { if (!string.IsNullOrWhiteSpace(p)) steamRoots.Add(p.Replace('/', '\\')); }
        try
        {
            Add(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string);
            Add(Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null) as string);
            Add(Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Valve\Steam", "InstallPath", null) as string);
        }
        catch { /* no registry access */ }
        Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam"));

        var libs = new List<string>();
        foreach (var root in steamRoots.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            libs.Add(root);
            try
            {
                var vdf = Path.Combine(root, "steamapps", "libraryfolders.vdf");
                if (File.Exists(vdf))
                    foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                        libs.Add(m.Groups[1].Value.Replace(@"\\", @"\"));
            }
            catch { /* unreadable library list */ }
        }
        foreach (var lib in libs.Distinct(StringComparer.OrdinalIgnoreCase))
            yield return Path.Combine(lib, "steamapps", "common", "Football Manager 27");
    }
}
