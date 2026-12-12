using System.Diagnostics;
using System.Text.RegularExpressions;

namespace RS2Monitor;

internal static class ProbePath
{
    // File.Exists hides access errors and dangling links. Walk from the volume down before reading a leaf.
    public static bool Exists(string path, bool directory)
    {
        var chain = new Stack<string>();
        for (string? ancestor = path; ancestor is not null; ancestor = Path.GetDirectoryName(ancestor)) chain.Push(ancestor);
        while (chain.TryPop(out var item))
        {
            FileAttributes attributes;
            try { attributes = File.GetAttributes(item); }
            catch (FileNotFoundException) { return false; }
            catch (DirectoryNotFoundException) { return false; }
            bool expectDirectory = chain.Count > 0 || directory;
            if (attributes.HasFlag(FileAttributes.ReparsePoint) || attributes.HasFlag(FileAttributes.Directory) != expectDirectory)
                throw new IOException($"Unexpected file type or reparse point at {item}. Review manually.");
        }
        return true;
    }

    public static byte[]? Read(string path)
    {
        if (!Exists(path, false)) return null;
        using var stream = File.OpenRead(path);
        if (stream.Length > 8 * 1024 * 1024) throw new InvalidDataException($"File too large to identify safely: {path}");
        var bytes = new byte[checked((int)stream.Length)];
        stream.ReadExactly(bytes);
        return bytes;
    }

    public static void Require(string path, bool directory)
    {
        if (!Exists(path, directory)) throw new IOException($"Missing {(directory ? "directory" : "file")}: {path}");
    }

    public static void Only(string path, params string[] allowed)
    {
        if (!Exists(path, true)) return;
        foreach (var entry in Directory.EnumerateFileSystemEntries(path))
            if (!allowed.Contains(Path.GetFileName(entry), StringComparer.Ordinal))
                throw new IOException($"Unknown asset at {entry}. Review manually.");
    }
}

internal sealed record ProbeEnvironment(string Game, string Win64, string Loader, string Layout, string LogStatus, string SettingsHash)
{
    const string BackupDirectory = "RS2Monitor-ConsoleProbe-backups";
    public string Mods => Path.Combine(Loader, "Mods");
    public string Probe => Path.Combine(Mods, "RS2ConsoleProbe");
    public string Scripts => Path.Combine(Probe, "scripts");
    public string Order => Path.Combine(Mods, "mods.txt");
    public string Backups => Path.Combine(Win64, BackupDirectory);
    public string Pending => Path.Combine(Backups, "pending.txt");

    public static string GameRoot(string input)
    {
        var path = input.Trim().Replace('/', '\\');
        if (!Regex.IsMatch(path, @"^[a-zA-Z]:\\") || path[3..].Split('\\').Any(part =>
            part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || part.EndsWith('.') || part.EndsWith(' ') ||
            Regex.IsMatch(part, @"^(?:CON|AUX|PRN|NUL|COM[1-9]|LPT[1-9])(?:\.|$)", RegexOptions.IgnoreCase)) ||
            new DriveInfo(path[..3]).DriveType == DriveType.Network)
            throw new IOException("Select a fully qualified local game folder without aliases or traversal.");
        path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        var win64 = Configuration.Win64(path);
        ProbePath.Require(Path.Combine(win64, "Romancing SaGa 2 RotS-Win64.exe"), false);
        ProbePath.Require(Path.Combine(path, "Game", "Content", "Paks"), true);
        return path;
    }

    public static ProbeEnvironment Detect(string input) => DetectLoader(GameRoot(input));

    public static ProbeEnvironment DetectLoader(string path)
    {
        var win64 = Configuration.Win64(path);
        var nested = Path.Combine(win64, "ue4ss");
        bool modern = ProbePath.Exists(nested, true);
        bool flatDll = ProbePath.Exists(Path.Combine(win64, "UE4SS.dll"), false);
        bool flatMods = ProbePath.Exists(Path.Combine(win64, "Mods"), true);
        if (modern && (flatDll || flatMods || ProbePath.Exists(Path.Combine(win64, "UE4SS-settings.ini"), false)))
            throw new IOException("Conflicting UE4SS layouts under Win64. Review the installation manually.");
        var loader = modern ? nested : win64;
        var mods = Path.Combine(loader, "Mods");
        // From <game>/Game/Binaries/Win64, UE4SS compares the third parent's name
        // with directories directly under its DLL root, before looking for the INI.
        var gameName = Path.GetFileName(path);
        if (gameName.Contains('~') || !modern && gameName.Equals(BackupDirectory, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Ambiguous game folder name for UE4SS working directory selection. Review manually.");
        ProbePath.Exists(Path.Combine(win64, "dwmapi.dll"), false);
        ProbePath.Require(Path.Combine(loader, "UE4SS.dll"), false);
        ProbePath.Require(mods, true);
        foreach (var directory in new[] { win64, loader, mods }.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            foreach (var entry in new DirectoryInfo(directory).EnumerateFileSystemInfos())
            {
                string name = entry.Name;
                if (directory == loader && entry is DirectoryInfo && name.Equals(gameName, StringComparison.OrdinalIgnoreCase))
                    throw new IOException($"Game-specific UE4SS directory at {entry.FullName}. Review manually.");
                if (directory == mods && entry is DirectoryInfo)
                {
                    // UE4SS registers the directory stem. A second directory such as Mod.old can claim Mod's name.
                    string stem = Path.GetFileNameWithoutExtension(name);
                    if ((stem.Equals("RS2ConsoleProbe", StringComparison.OrdinalIgnoreCase) && name != "RS2ConsoleProbe") ||
                        (stem.Equals("RS2GenerationDebug", StringComparison.OrdinalIgnoreCase) && name != "RS2GenerationDebug"))
                        throw new IOException($"Ambiguous managed mod directory at {entry.FullName}. Review manually.");
                }
                bool standardIni = directory == loader && name.Equals("UE4SS-settings.ini", StringComparison.OrdinalIgnoreCase);
                bool redirect = Regex.IsMatch(name, @"^UE4SS.*(?:path|root|directory)|^UE4SS.*\.ini$|^mods?.*(?:paths?|folders?|director(?:y|ies))(?:\.(?:ini|txt|json))?$|^mods\.(?:json|ini)$",
                    RegexOptions.IgnoreCase);
                if (name.Contains("override", StringComparison.OrdinalIgnoreCase) || redirect && !standardIni ||
                    directory != mods && name.Equals("mods.txt", StringComparison.OrdinalIgnoreCase))
                    throw new IOException($"Possible UE4SS override: {entry.FullName}. Review manually.");
                if (directory == mods && entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
                    throw new IOException($"Reparse point in Mods: {entry.FullName}");
                // Keep rejecting other directories with competing settings as well.
                if (directory != mods && entry is DirectoryInfo && !entry.FullName.Equals(nested, StringComparison.OrdinalIgnoreCase) &&
                    !name.Equals("Mods", StringComparison.OrdinalIgnoreCase) &&
                    !name.Equals(BackupDirectory, StringComparison.OrdinalIgnoreCase) &&
                    ProbePath.Exists(Path.Combine(entry.FullName, "UE4SS-settings.ini"), false))
                    throw new IOException($"Additional UE4SS settings under {entry.FullName}. Review manually.");
            }
        }
        foreach (var scope in new[] { EnvironmentVariableTarget.Process, EnvironmentVariableTarget.User, EnvironmentVariableTarget.Machine })
        {
            try
            {
                if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("UE4SS_MODS_PATHS", scope)))
                    throw new IOException($"UE4SS_MODS_PATHS is set in the {scope} environment. Review manually.");
            }
            catch (System.Security.SecurityException e)
            {
                throw new IOException($"Cannot inspect UE4SS_MODS_PATHS in the {scope} environment.", e);
            }
        }
        var ini = ProbePath.Read(Path.Combine(loader, "UE4SS-settings.ini"));
        var consoleValues = new List<string>();
        if (ini is not null) InspectSettings(new ProbeText(ini).Value, consoleValues);
        bool log = ProbePath.Exists(Path.Combine(loader, "UE4SS.log"), false);
        var logStatus = $"UE4SS.log {(log ? "present" : "absent")}. Active file output unverified.";
        if (consoleValues.Count > 0) logStatus += " Console settings in INI: " + string.Join(", ", consoleValues) + ".";
        if (ProbePath.Exists(Path.Combine(mods, "RS2GenerationDebug", "enabled.txt"), false))
            throw new IOException("RS2GenerationDebug/enabled.txt is present. Review legacy activation manually.");
        return new(path, win64, loader, modern ? "Nested layout (4.0.0 family)" : "Win64 layout (3.0.1 family)",
            logStatus, ini is null ? "-" : Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(ini)));
    }

    static void InspectSettings(string text, List<string> consoleValues)
    {
        string section = "";
        var overrideSections = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var overrideKeys = new HashSet<(string Section, string Key)>();
        foreach (var raw in Regex.Split(text, @"\r\n|\r|\n"))
        {
            if (string.IsNullOrWhiteSpace(raw) || raw.TrimStart()[0] is ';' or '#') continue;
            var line = raw.Trim(' ');
            if (line.StartsWith('['))
            {
                if (!Regex.IsMatch(line, @"^\[[A-Za-z][A-Za-z0-9_]*\]\z"))
                    throw new InvalidDataException("Unrecognized UE4SS-settings.ini section. Review manually.");
                section = line[1..^1];
                if (section.Contains("Override", StringComparison.OrdinalIgnoreCase) && !overrideSections.Add(section))
                    throw new InvalidDataException($"Duplicate UE4SS section [{section}]. Review manually.");
                continue;
            }
            int equals = line.IndexOf('=');
            if (equals <= 0) throw new InvalidDataException("Unrecognized UE4SS-settings.ini syntax. Review manually.");
            var key = line[..equals].TrimEnd(' ');
            var value = line[(equals + 1)..].Trim(' ');
            if (!Regex.IsMatch(key, @"^[+-]?[A-Za-z][A-Za-z0-9_]*\z"))
                throw new InvalidDataException("Unrecognized UE4SS-settings.ini key. Review manually.");
            if (section.Contains("Override", StringComparison.OrdinalIgnoreCase))
            {
                bool standard = (section, key) switch
                {
                    ("Overrides", "ModsFolderPath" or "ControllingModsTxt") => value.Length == 0,
                    ("EngineVersionOverride", "PointerHash") => value is "" or "Auto",
                    ("EngineVersionOverride", "MajorVersion" or "MinorVersion" or "DebugBuild" or "Stats") => value.Length == 0,
                    _ => false
                };
                if (!standard || !overrideKeys.Add((section, key)))
                    throw new IOException($"Custom or ambiguous UE4SS setting [{section}] {key}. Review manually.");
            }
            else if (Regex.IsMatch(key, @"override|ControllingModsTxt|mod.*(?:folder|director(?:y|ies)|path)|(?:folder|director(?:y|ies)|path).*mod", RegexOptions.IgnoreCase))
                throw new IOException($"Unexpected UE4SS setting [{section}] {key}. Review manually.");
            if (section == "Debug" && key is ("ConsoleEnabled" or "GuiConsoleEnabled" or "GuiConsoleVisible"))
                consoleValues.Add($"{key} = {value}");
        }
    }

    public static bool IsGameRunning()
    {
        foreach (var name in new[] { "Romancing SaGa 2 RotS-Win64", "Romancing SaGa 2 RotS" })
        {
            var processes = Process.GetProcessesByName(name);
            try { if (processes.Length > 0) return true; }
            finally { foreach (var process in processes) process.Dispose(); }
        }
        return false;
    }
}
