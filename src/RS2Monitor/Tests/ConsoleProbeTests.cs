using System.Diagnostics;
using System.Text;
using Microsoft.Win32.SafeHandles;
using static RS2Monitor.TestAssert;

namespace RS2Monitor;

internal static class ConsoleProbeTests
{
    static void Reject(Action action, string contains)
    {
        try { action(); }
        catch (IOException e) when (e.Message.Contains(contains, StringComparison.OrdinalIgnoreCase)) { return; }
        throw new Exception($"Expected rejection containing '{contains}'.");
    }

    static byte[] Encoded(Encoding encoding, string value) => [.. encoding.GetPreamble(), .. encoding.GetBytes(value)];

    public static void Run(string temp)
    {
        LoadOrder();
        foreach (bool nested in new[] { false, true })
        {
            var root = Path.Combine(temp, nested ? "nested layout" : "flat layout");
            Directory.CreateDirectory(Path.Combine(root, "Game", "Content", "Paks"));
            string win = Configuration.Win64(root);
            string loader = nested ? Path.Combine(win, "ue4ss") : win;
            var mods = Directory.CreateDirectory(Path.Combine(loader, "Mods")).FullName;
            string exe = Path.Combine(win, "Romancing SaGa 2 RotS-Win64.exe");
            string dll = Path.Combine(loader, "UE4SS.dll");
            string ini = Path.Combine(loader, "UE4SS-settings.ini");
            string order = Path.Combine(mods, "mods.txt");
            string probe = Path.Combine(mods, "RS2ConsoleProbe");
            string scripts = Path.Combine(probe, "scripts");
            string main = Path.Combine(scripts, "main.lua");
            var encoding = new UTF8Encoding(!nested);
            string settings = "[Overrides]\r\nModsFolderPath =\r\n" +
                (nested ? "; +ModsFolderPaths = ../example\r\nControllingModsTxt =\r\n" : "") +
                "[EngineVersionOverride]\r\nMajorVersion =\r\nMinorVersion =\r\n" +
                (nested ? "DebugBuild =\r\nStats =\r\nPointerHash = Auto\r\n" : "") +
                "[Debug]\r\nConsoleEnabled = 1\r\nGuiConsoleEnabled = 1\r\n";
            File.WriteAllText(exe, "fixture exe");
            File.WriteAllText(dll, "fixture DLL");
            File.WriteAllText(ini, settings, encoding);
            var other = Directory.CreateDirectory(Path.Combine(mods, "Other")).FullName;
            File.WriteAllText(Path.Combine(other, "keep"), "other mod");
            const string original = "Other : 1\r\n; 他のMod\nRS2GenerationDebug : 0\r\nKeybinds : 1";
            var originalBytes = Encoded(encoding, original);
            File.WriteAllBytes(order, originalBytes);
            string bundle = Directory.CreateDirectory(Path.Combine(root, "bundled scripts")).FullName;
            foreach (string name in ConsoleProbeManager.Names)
                File.Copy(Path.Combine(DistributionPaths.ConsoleProbeScripts, name), Path.Combine(bundle, name));
            bool running = false;
            var manager = new ConsoleProbeManager(bundle, () => running);
            ProbeStatus Status() => manager.Inspect(root);
            string Apply(ProbeAction action) => manager.Apply(Status(), action);
            var absent = Status();
            var env = absent.Environment ?? throw new Exception($"Missing fixture environment: {absent.Detail}");
            Check(absent.Allows(ProbeAction.Install) && env.Loader == loader);
            Check(env.LogStatus.Contains("ConsoleEnabled = 1") && env.LogStatus.Contains("GuiConsoleEnabled = 1") &&
                env.LogStatus.Contains("absent") && env.LogStatus.Contains("unverified"));
            string log = Path.Combine(loader, "UE4SS.log");
            File.WriteAllText(log, "archived log");
            File.WriteAllText(ini, settings.Replace("GuiConsoleEnabled = 1", "GuiConsoleEnabled = 0"), encoding);
            var withLog = Status();
            Check(withLog.Environment is { } logged && logged.LogStatus.Contains("GuiConsoleEnabled = 0") &&
                logged.LogStatus.Contains("present") && logged.LogStatus.Contains("unverified"));
            File.WriteAllText(ini, settings, encoding);
            running = true;
            Check(!Status().Allows(ProbeAction.Install));
            Reject(() => manager.Apply(absent, ProbeAction.Install), "confirmation");
            running = false;
            File.AppendAllText(ini, "; externally edited\n");
            Reject(() => manager.Apply(absent, ProbeAction.Install), "confirmation");
            File.WriteAllText(ini, settings, encoding);
            var backup = Apply(ProbeAction.Install);
            Check(Status().State == ProbeState.Current && !Status().Allows(ProbeAction.Update));
            Check(!backup.StartsWith(mods + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
            Check(File.ReadAllBytes(Path.Combine(backup, "before", "mods.txt")).SequenceEqual(originalBytes));
            var active = original.Replace("Keybinds", "RS2ConsoleProbe : 1\r\nKeybinds");
            var activeBytes = Encoded(encoding, active);
            Check(File.ReadAllBytes(order).SequenceEqual(activeBytes));
            foreach (string name in ConsoleProbeManager.Names)
                Check(File.ReadAllBytes(Path.Combine(scripts, name)).SequenceEqual(File.ReadAllBytes(Path.Combine(bundle, name))));

            File.AppendAllText(Path.Combine(bundle, "main.lua"), "\n-- simulated next release\n");
            Check(Status().State == ProbeState.Different && Status().Allows(ProbeAction.Update));
            // Update pins the existing scripts directory without DELETE access. Exercise
            // the pin after the normal capture and publication of its child have succeeded.
            bool renameDenied = false;
            var pinnedUpdate = new ConsoleProbeManager(bundle, () => false, changed =>
            {
                if (changed == main)
                    renameDenied = !RenameScriptsFromChild(probe);
            });
            pinnedUpdate.Apply(Status(), ProbeAction.Update);
            Check(renameDenied && !Directory.Exists(Path.Combine(probe, "scripts-moved")));
            Check(File.ReadAllBytes(main).SequenceEqual(File.ReadAllBytes(Path.Combine(bundle, "main.lua"))));
            Check(RenameScriptsFromChild(probe));
            Check(RenameScriptsFromChild(probe, restore: true));
            File.Delete(main);
            Check(Status().State == ProbeState.Incomplete);
            Apply(ProbeAction.Update);
            File.WriteAllBytes(order, Encoded(encoding, active.Replace("Probe : 1", "Probe : 0")));
            Check(Status().State == ProbeState.Disabled && Status().Allows(ProbeAction.Update));
            Apply(ProbeAction.Update);
            Check(Status().State == ProbeState.Current && File.ReadAllBytes(order).SequenceEqual(activeBytes));
            File.AppendAllText(main, "-- user edit");
            Check(Status().State == ProbeState.Different && Status().Blocked);
            File.Copy(Path.Combine(bundle, "main.lua"), main, true);

            var extra = Path.Combine(scripts, "export-quests.lua");
            File.WriteAllText(extra, "old or user-owned script");
            Check(Status().Blocked && Status().Detail.Contains(extra));
            File.Delete(extra);
            string marker = Path.Combine(probe, "enabled.txt");
            File.WriteAllText(marker, "");
            Check(Status().Blocked);
            File.Delete(marker);
            var legacy = Directory.CreateDirectory(Path.Combine(mods, "RS2GenerationDebug")).FullName;
            File.WriteAllText(Path.Combine(legacy, "enabled.txt"), "");
            Check(Status().Blocked);
            File.Delete(Path.Combine(legacy, "enabled.txt"));
            foreach (var alias in new[] { "RS2ConsoleProbe.old", "rs2generationdebug.backup" })
            {
                string directory = Directory.CreateDirectory(Path.Combine(mods, alias)).FullName;
                Check(Status().Blocked && Status().Detail.Contains(directory));
                Directory.Delete(directory);
            }

            BlockedLoadOrders(order, Status);
            File.WriteAllBytes(order, activeBytes);
            void CheckInstalledAssets()
            {
                Check(File.ReadAllBytes(order).SequenceEqual(activeBytes));
                foreach (string name in ConsoleProbeManager.Names)
                    Check(File.ReadAllBytes(Path.Combine(scripts, name)).SequenceEqual(File.ReadAllBytes(Path.Combine(bundle, name))));
                Check(File.ReadAllText(Path.Combine(other, "keep")) == "other mod");
            }
            int archives = Directory.GetDirectories(env.Backups).Length;
            using (ProbeTransaction.OpenDirectory(scripts, FileShare.ReadWrite))
                Reject(() => Apply(ProbeAction.Uninstall), "Win32 error 32");
            Check(Directory.GetDirectories(env.Backups).Length == archives && !ProbePath.Exists(env.Pending, false));
            CheckInstalledAssets();
            MarkerCollisions(env, bundle, Status, CheckInstalledAssets);
            var failedRemoval = new ConsoleProbeManager(bundle, () => false, changed =>
            {
                if (changed == main) throw new IOException("interrupted uninstall");
            });
            Reject(() => failedRemoval.Apply(Status(), ProbeAction.Uninstall), "rolled back");
            Check(Status().State == ProbeState.Current && File.ReadAllBytes(order).SequenceEqual(activeBytes));
            // Fail between the two directory removals. Restore the scripts name and files
            // while the original (unlinked) directory still has an independent reader.
            const FileShare shared = FileShare.ReadWrite | FileShare.Delete;
            using (ProbeTransaction.OpenDirectory(scripts, shared))
            {
                bool interrupted = false;
                var afterUnlink = new ConsoleProbeManager(bundle, () =>
                {
                    if (!interrupted && !ProbePath.Exists(scripts, true))
                    {
                        interrupted = true;
                        throw new IOException("interrupted after unlink");
                    }
                    return false;
                });
                Reject(() => afterUnlink.Apply(Status(), ProbeAction.Uninstall), "rolled back");
                Check(interrupted && !ProbePath.Exists(env.Pending, false) && Status().State == ProbeState.Current);
                CheckInstalledAssets();
            }
            BlockedSettings(ini, Status);
            File.Delete(ini);
            Check(Status().State == ProbeState.Current);
            string gameSpecific = Directory.CreateDirectory(Path.Combine(loader, Path.GetFileName(root))).FullName;
            string specificIni = Path.Combine(gameSpecific, "UE4SS-settings.ini");
            Check(Status().Blocked && Status().Detail.Contains(gameSpecific));
            File.WriteAllText(specificIni, settings);
            Check(Status().Blocked);
            File.Delete(specificIni);
            Directory.Delete(gameSpecific);
            File.WriteAllText(ini, settings, encoding);
            CheckEnvironmentOverride(Status);
            string json = Path.Combine(mods, "mods.json");
            File.WriteAllText(json, "{}");
            Check(Status().Blocked);
            File.Delete(json);
            var overrides = Path.Combine(loader, "UE4SS-settings.override.ini");
            File.WriteAllText(overrides, "");
            Check(Status().Blocked);
            File.Delete(overrides);
            string redirect = Path.Combine(win, "ue4ss_path.txt");
            File.WriteAllText(redirect, "alternative");
            Check(Status().Blocked);
            File.Delete(redirect);
            string conflict = nested ? Path.Combine(win, "Mods") : Path.Combine(win, "ue4ss");
            Directory.CreateDirectory(conflict);
            Check(Status().Blocked);
            Directory.Delete(conflict);

            using (ProbeTransaction.OpenDirectory(probe, shared))
            {
                SafeFileHandle? reader = null;
                try
                {
                    var heldRemoval = new ConsoleProbeManager(bundle, () => false, changed =>
                    {
                        if (changed == order) reader = ProbeTransaction.OpenDirectory(scripts, shared);
                    });
                    heldRemoval.Apply(Status(), ProbeAction.Uninstall);
                    Check(reader is { IsClosed: false } && !ProbePath.Exists(scripts, true) && !ProbePath.Exists(probe, true));
                    Check(!ProbePath.Exists(env.Pending, false));
                }
                finally { reader?.Dispose(); }
            }
            Check(!Directory.Exists(probe) && Status().State == ProbeState.Absent);
            Check(File.ReadAllBytes(order).SequenceEqual(originalBytes));
            Check(File.ReadAllText(Path.Combine(other, "keep")) == "other mod");
            Check(File.ReadAllText(dll) == "fixture DLL" && File.ReadAllText(ini) == settings);
            Check(File.ReadAllText(exe) == "fixture exe" && File.ReadAllText(log) == "archived log");
            Junction(temp, mods, manager, root);

            var confirmed = Status();
            var failing = new ConsoleProbeManager(bundle, () => false, _ =>
            {
                Task.Run(() => Reject(() => manager.Apply(confirmed, ProbeAction.Install), "another")).GetAwaiter().GetResult();
                throw new IOException("injected failure");
            });
            Reject(() => failing.Apply(confirmed, ProbeAction.Install), "rolled back");
            Check(!Directory.Exists(probe) && Status().State == ProbeState.Absent && File.ReadAllBytes(order).SequenceEqual(originalBytes));

            var external = new ConsoleProbeManager(bundle, () => false, changed =>
            {
                File.WriteAllText(changed, "external change");
                throw new IOException("injected external edit");
            });
            Reject(() => external.Apply(Status(), ProbeAction.Install), "Manual recovery");
            Check(File.ReadAllText(main) == "external change" && File.ReadAllBytes(order).SequenceEqual(originalBytes));
            Check(Status().Blocked && Status().Detail.Contains("Backup:") && Status().Detail.Contains(probe));
            DeleteFixture(root);
        }
        LongPaths(temp);
    }

    static bool RenameScriptsFromChild(string directory, bool restore = false)
    {
        // Both commands use fixed fixture names. The working directory is supplied separately.
        string args = restore ? "/d /c ren scripts-moved scripts" : "/d /c ren scripts scripts-moved";
        var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), args)
        { WorkingDirectory = directory, UseShellExecute = false, CreateNoWindow = true };
        using var process = Process.Start(info)!;
        process.WaitForExit();
        return process.ExitCode == 0;
    }

    static void MarkerCollisions(ProbeEnvironment env, string bundle, Func<ProbeStatus> status, Action checkAssets)
    {
        foreach (bool collideAtDestination in new[] { false, true })
        {
            var existing = Directory.GetDirectories(env.Backups).ToHashSet(StringComparer.OrdinalIgnoreCase);
            string? prepared = null;
            var foreign = Encoding.UTF8.GetBytes("other writer's file");
            var competing = new ConsoleProbeManager(bundle, () =>
            {
                // The final verification runs after plan.txt is closed and before publication.
                if (prepared is null)
                {
                    var candidate = Directory.GetDirectories(env.Backups).SingleOrDefault(dir =>
                        !existing.Contains(dir) && File.Exists(Path.Combine(dir, "plan.txt")));
                    if (candidate is not null)
                    {
                        prepared = candidate;
                        using var writer = new FileStream(collideAtDestination ? env.Pending : Path.Combine(candidate, "pending.tmp"),
                            FileMode.CreateNew, FileAccess.Write, FileShare.None);
                        writer.Write(foreign);
                    }
                }
                return false;
            }, _ => throw new Exception("User assets changed before marker publication."));
            Reject(() => competing.Apply(status(), ProbeAction.Uninstall), "Could not prepare changes");
            string archive = prepared ?? throw new Exception("Marker collision was not injected.");
            string staged = Path.Combine(archive, "pending.tmp");
            checkAssets();
            if (collideAtDestination)
            {
                Check(File.ReadAllBytes(env.Pending).SequenceEqual(foreign) && status().Blocked);
                var marker = Encoding.UTF8.GetBytes($"Uninstall\nTarget: {env.Probe}\nLoad order: {env.Order}\nBackup: {archive}\n");
                Check(File.ReadAllBytes(staged).SequenceEqual(marker));
                File.Delete(env.Pending); // The fixture created and verified this marker.
            }
            else Check(!ProbePath.Exists(env.Pending, false) && File.ReadAllBytes(staged).SequenceEqual(foreign));
            Check(status().State == ProbeState.Current);
        }
    }

    static void LongPaths(string temp)
    {
        foreach (string invalid in new[] { "relative", @"\rooted", @"C:relative", @"\\server\share", @"\\?\C:\test", @"\\.\C:\test",
            @"C:\one\..\two", @"C:\one\.\two", @"C:\one\\two", @"C:\one/two", @"C:\name.", @"C:\name ",
            @"C:\name:stream", @"C:\NUL.txt", @"C:\COM¹", @"C:\CONOUT$" })
            Reject(() => ProbeTransaction.Win32DirectoryPath(invalid), "directory");

        string fixture = Path.Combine(temp, "日本語 長いパス");
        string root = fixture;
        while (Path.Combine(Configuration.Win64(root), "RS2Monitor-ConsoleProbe-backups").Length < 248)
            root = Path.Combine(root, "バックアップ 検証");

        Directory.CreateDirectory(Path.Combine(root, "Game", "Content", "Paks"));
        string win = Configuration.Win64(root);
        string loader = Path.Combine(win, "ue4ss");
        string mods = Directory.CreateDirectory(Path.Combine(loader, "Mods")).FullName;
        File.WriteAllText(Path.Combine(win, "Romancing SaGa 2 RotS-Win64.exe"), "fixture exe");
        File.WriteAllText(Path.Combine(loader, "UE4SS.dll"), "fixture DLL");
        string other = Path.Combine(Directory.CreateDirectory(Path.Combine(mods, "Other")).FullName, "keep");
        File.WriteAllText(other, "other mod");
        var originalOrder = Encoded(Encoding.UTF8, "; 他のMod\r\nOther : 1");
        File.WriteAllBytes(Path.Combine(mods, "mods.txt"), originalOrder);

        string bundle = DistributionPaths.ConsoleProbeScripts;
        var manager = new ConsoleProbeManager(bundle, () => false);
        ProbeStatus Status() => manager.Inspect(root);
        var initial = Status();
        var env = initial.Environment ?? throw new Exception($"Missing long-path fixture environment: {initial.Detail}");
        string name = "rs2_export_investigation.lua";
        string target = Path.Combine(env.Scripts, name);
        var script = File.ReadAllBytes(Path.Combine(bundle, name));
        Check(env.Backups.Length >= 248 && !Directory.Exists(env.Backups) && target.Length > 260);
        Check(ProbeTransaction.Win32DirectoryPath(env.Backups) == @"\\?\" + env.Backups);

        string install = manager.Apply(initial, ProbeAction.Install);
        string savedOrder = Path.Combine(install, "before", "mods.txt");
        Check(install.Length > 260 && savedOrder.Length > 260 && File.ReadAllBytes(savedOrder).SequenceEqual(originalOrder));
        Check(Status().State == ProbeState.Current && File.ReadAllBytes(target).SequenceEqual(script));
        var activeOrder = File.ReadAllBytes(env.Order);

        File.Delete(target);
        Check(Status().State == ProbeState.Incomplete);
        manager.Apply(Status(), ProbeAction.Update);
        Check(Status().State == ProbeState.Current && File.ReadAllBytes(target).SequenceEqual(script));

        // Stop after both the load order and the long destination have been changed.
        bool interruptedAtTarget = false;
        var interrupted = new ConsoleProbeManager(bundle, () => false, changed =>
        {
            if (changed != target) return;
            interruptedAtTarget = true;
            throw new IOException("interrupted long-path uninstall");
        });
        Reject(() => interrupted.Apply(Status(), ProbeAction.Uninstall), "rolled back");
        Check(interruptedAtTarget && Status().State == ProbeState.Current && File.ReadAllBytes(target).SequenceEqual(script));
        Check(File.ReadAllBytes(env.Order).SequenceEqual(activeOrder) && !ProbePath.Exists(env.Pending, false));

        string uninstall = manager.Apply(Status(), ProbeAction.Uninstall);
        Check(Status().State == ProbeState.Absent && !Directory.Exists(env.Probe));
        Check(File.ReadAllBytes(Path.Combine(uninstall, "before", name)).SequenceEqual(script));
        Check(File.ReadAllBytes(savedOrder).SequenceEqual(originalOrder) && File.ReadAllBytes(env.Order).SequenceEqual(originalOrder));
        Check(File.ReadAllText(other) == "other mod");
        DeleteFixture(fixture);
    }

    static void LoadOrder()
    {
        foreach (var encoding in new[] { new UTF8Encoding(false), new UTF8Encoding(true) })
        foreach (string newline in new[] { "\n", "\r\n" })
        foreach (string baseline in new[] { "", "; 日本語", " Other : 0", $"Other : 1{newline}Keybinds : 1", $"Other : 1{newline}" })
        {
            // A terminated first line keeps the BOM away from the entry inserted by the editor.
            var bytes = Encoded(encoding, (encoding.GetPreamble().Length > 0 ? "; header" + newline : "") + baseline);
            var active = new ProbeLoadOrder(bytes).Edit(false);
            Check(new ProbeLoadOrder(active).Enabled == true);
            Check(new ProbeLoadOrder(active).Edit(true).SequenceEqual(bytes));
        }
        const string prefix = "# RS2ConsoleProbe : 1\r\n; RS2GenerationDebug : 1\n";
        const string suffix = "Other : 0 ; keep me\nKeybinds : 1";
        var disabled = Encoded(Encoding.UTF8, prefix + "  RS2ConsoleProbe  :  0  \r\n" + suffix);
        var rows = new ProbeLoadOrder(disabled);
        Check(rows.Enabled == false);
        Check(rows.Edit(false).SequenceEqual(Encoded(Encoding.UTF8, prefix + "  RS2ConsoleProbe  :  1  \r\n" + suffix)));
        Check(rows.Edit(true).SequenceEqual(Encoded(Encoding.UTF8, prefix + suffix)));
    }

    static void BlockedLoadOrders(string order, Func<ProbeStatus> status)
    {
        void Blocked(byte[] bytes)
        {
            File.WriteAllBytes(order, bytes);
            var inspected = status();
            Check(inspected.Blocked && inspected.State == ProbeState.Unknown && File.ReadAllBytes(order).SequenceEqual(bytes));
        }

        foreach (string name in new[] { "RS2ConsoleProbe", "RS2GenerationDebug" })
        {
            foreach (string line in new[] { name + " : 1 ; note", name + " : 0 # note", name.ToLowerInvariant() + " : 0",
                name.Insert(3, " ") + " : 1", name.Insert(3, "\u2003") + " : 0", name + "\t: 1",
                name + " :\u00a01", name + " : 0 : 1", name + " : 1extra", name + " : 2",
                name + " : 0\n" + name + " : 0", name + " : 1\n" + name.ToLowerInvariant() + " : 0" })
                Blocked(Encoding.UTF8.GetBytes(line));
            Blocked(Encoded(Encoding.UTF8, name + " : 0\nOther : 1"));
        }
        foreach (string line in new[] { "RS2GenerationDebug : 1", "Other = 1", "Other : 2", "Bad~1 : 1",
            "; ignored\rRS2ConsoleProbe : 1\n", "Other : 1\rRS2ConsoleProbe : 1", "Other : 0\n\uFEFFKeybinds : 1" })
            Blocked(Encoding.UTF8.GetBytes(line));
        foreach (string first in new[] { "", "; unterminated", "Keybinds : 1\r\nOther : 1" })
            Blocked(Encoded(Encoding.UTF8, first));
        foreach (var encoding in new Encoding[] { Encoding.Unicode, Encoding.BigEndianUnicode,
            new UTF32Encoding(false, true), new UTF32Encoding(true, true) })
            Blocked(Encoded(encoding, "Other : 1\r\nRS2ConsoleProbe : 1"));
    }

    static void BlockedSettings(string ini, Func<ProbeStatus> status)
    {
        foreach (var settings in new[] { "ModsFolderPaths = D:\\Elsewhere", "ModsFolderPaths = Mods;../other",
            "[Overrides]\nModsFolderPath = Mods", "[Overrides]\nControllingModsTxt = other.txt",
            "[Overrides]\n+ModsFolderPaths = ../Extra", "[Overrides]\n-ModsFolderPaths = Mods",
            "[Overrides]\n+ModsFolderPaths =", "[Overrides]\nModsFolderPaths =",
            "[Overrides]\nModsFolderPath =\nModsFolderPath =", "[Overrides]\nControllingModsTxt =\ncontrollingmodstxt =",
            "[Overrides]\nControlling ModsTxt =", "[Overrides]\nControllingModsTxt =\u00a0",
            "[Overrides]\nOther = active", "[Overrides ]\nModsFolderPath =",
            "[General]\nControllingModsTxt = other.txt", "[EngineVersionOverride]\nPointerHash = Murmur32",
            "[EngineVersionOverride]\nMajorVersion = 5", "[EngineVersionOverride]\nPointerHash = Auto\nPointerHash =",
            "[OtherOverride]\nPointerHash = Auto" })
        {
            File.WriteAllText(ini, settings);
            Check(status().Blocked && File.ReadAllText(ini) == settings);
        }
    }

    static void CheckEnvironmentOverride(Func<ProbeStatus> status)
    {
        const string key = "UE4SS_MODS_PATHS";
        const EnvironmentVariableTarget scope = EnvironmentVariableTarget.Process;
        string? before = Environment.GetEnvironmentVariable(key, scope);
        try
        {
            Environment.SetEnvironmentVariable(key, "fixture-extra-mods", scope);
            var inspected = status();
            Check(inspected.Blocked && inspected.Detail.Contains(key));
        }
        finally { Environment.SetEnvironmentVariable(key, before, scope); }
    }

    static void Junction(string temp, string mods, ConsoleProbeManager manager, string root)
    {
        // A local directory junction needs no symlink privilege. Both endpoints belong to this fixture.
        string link = Path.Combine(mods, "RS2ConsoleProbe");
        string target = Directory.CreateDirectory(Path.Combine(temp, "junction target")).FullName;
        var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe")) { UseShellExecute = false, CreateNoWindow = true };
        // Fixed relative operands avoid interpreting the user's temporary directory as cmd syntax.
        info.WorkingDirectory = mods;
        string relative = Path.GetRelativePath(mods, target);
        if (relative.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('.' or '\\' or ' ')))
            throw new IOException("Unexpected relative fixture path.");
        info.Arguments = $"/d /c mklink /J RS2ConsoleProbe \"{relative}\"";
        using var process = Process.Start(info)!;
        process.WaitForExit();
        Check(process.ExitCode == 0);
        try
        {
            var status = manager.Inspect(root);
            Check(status.Blocked && status.Detail.Contains("reparse point", StringComparison.OrdinalIgnoreCase));
            Check(!Directory.EnumerateFileSystemEntries(target).Any());
        }
        finally { Directory.Delete(link); Directory.Delete(target); }
    }

    static void DeleteFixture(string path)
    {
        ProbePath.Require(path, true);
        foreach (var entry in new DirectoryInfo(path).EnumerateFileSystemInfos())
        {
            if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new IOException($"Unexpected link in fixture: {entry.FullName}");
            if (entry is DirectoryInfo) DeleteFixture(entry.FullName); else entry.Delete();
        }
        Directory.Delete(path);
    }
}
