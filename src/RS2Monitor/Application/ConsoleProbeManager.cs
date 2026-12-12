using System.Security.Cryptography;
using System.Text;

namespace RS2Monitor;

internal enum ProbeState { Absent, Current, Different, Incomplete, Disabled, Unknown }
internal enum ProbeAction { Install, Update, Uninstall }

internal sealed record ProbeStatus(ProbeState State, ProbeEnvironment? Environment, string Detail, bool Blocked, string Fingerprint, bool GameFound)
{
    public bool Allows(ProbeAction action) => !Blocked && action switch
    {
        ProbeAction.Install => State == ProbeState.Absent,
        ProbeAction.Update => State is ProbeState.Different or ProbeState.Incomplete or ProbeState.Disabled,
        ProbeAction.Uninstall => State is not (ProbeState.Absent or ProbeState.Unknown),
        _ => false
    };
}

internal sealed class ConsoleProbeManager
{
    internal static readonly string[] Names = ["main.lua", "rs2_common_paths.lua", "rs2_console_probe.lua",
        "rs2_export_investigation.lua", "rs2_export_quests.lua"];
    // Source bytes at b949058, by filename. An older unmanaged script must have known provenance.
    static readonly string[] Baseline = [
        "FDC33E312E8FF14C173E96733396188A8E508FFFC5A3335D9A5E1350F4F4A0DA",
        "9C0938B8199D8EF1814D7D3B2E943E90670137C5F239E6A886885564C6FD295D",
        "BB1A888B6090C0D19E2CA7A9C41D1B3D90258EC3521F73B216F5BAF4EEB9E051",
        "EF053424CBB7E54E265E33DE525D55E91DDC94DD0C219167160CC0C190E08E10",
        "8954BAF540E6FBDFD9EBE7E87E308A2583D5BBC601057D4F6BA058E6E276D565"];
    readonly string bundle;
    readonly Func<bool> running;
    readonly Action<string>? afterChange;

    public ConsoleProbeManager() : this(DistributionPaths.ConsoleProbeScripts, ProbeEnvironment.IsGameRunning) { }
    internal ConsoleProbeManager(string bundle, Func<bool> running, Action<string>? afterChange = null)
    { this.bundle = bundle; this.running = running; this.afterChange = afterChange; }

    internal static string Hash(byte[]? bytes) => bytes is null ? "-" : Convert.ToHexString(SHA256.HashData(bytes));
    internal static bool Same(byte[]? a, byte[]? b) => a is null ? b is null : b is not null && a.AsSpan().SequenceEqual(b);

    internal sealed record Inventory(ProbeEnvironment Env, byte[][] Bundle, byte[]?[] Files, byte[] Order,
        ProbeLoadOrder Entries, bool ProbeExists, bool ScriptsExist)
    {
        public string Fingerprint => string.Join("|", new[] { Env.Loader, Env.SettingsHash, ProbeExists.ToString(),
            ScriptsExist.ToString(), Hash(Order) }.Concat(Bundle.Select(Hash)).Concat(Files.Select(Hash)));
    }

    Inventory Read(ProbeEnvironment env)
    {
        ProbePath.Only(bundle, Names);
        var assets = Names.Select(n => ProbePath.Read(Path.Combine(bundle, n)) is { Length: > 0 } bytes
            ? bytes : throw new IOException($"Missing bundled Console Probe asset: {n}")).ToArray();
        if (ProbePath.Exists(Path.Combine(env.Probe, "enabled.txt"), false))
            throw new IOException("Console Probe has enabled.txt. Review its activation method manually.");
        ProbePath.Only(env.Probe, "scripts");
        ProbePath.Only(env.Scripts, Names);
        var files = Names.Select(n => ProbePath.Read(Path.Combine(env.Scripts, n))).ToArray();
        var order = ProbePath.Read(env.Order) ?? throw new IOException($"Missing {env.Order}. Review UE4SS activation manually.");
        return new(env, assets, files, order, new ProbeLoadOrder(order), ProbePath.Exists(env.Probe, true), ProbePath.Exists(env.Scripts, true));
    }

    ProbeStatus Describe(Inventory data)
    {
        int present = 0, different = 0;
        string? unknown = null;
        for (int i = 0; i < Names.Length; i++)
        {
            if (data.Files[i] is not { } bytes) continue;
            present++;
            if (Same(bytes, data.Bundle[i])) continue;
            different++;
            string hash = Hash(bytes);
            bool legacyMain = i == 0 && hash is "B2A3BDB905C030464A666D8166D1D89CDC1440DEAC3B576FE7148310EC74003B"
                or "760A1AE055C743C356E70045FC7D489E0782EBE33BA9F0B444AD0ED7928CF2E2";
            if (!legacyMain && hash != Baseline[i]) unknown = Path.Combine(data.Env.Scripts, Names[i]);
        }
        var (state, detail) = (present, data.ProbeExists, data.Entries.Enabled) switch
        {
            (0, false, null) => (ProbeState.Absent, "Not installed"),
            _ when present < Names.Length => (ProbeState.Incomplete, $"{present} of {Names.Length} scripts present"),
            _ when different > 0 => (ProbeState.Different, $"{different} scripts differ from the bundle"),
            (_, _, not true) => (ProbeState.Disabled, "Installed, disabled in mods.txt"),
            _ => (ProbeState.Current, "Installed and matches the bundle")
        };
        if (unknown is not null) detail += $". Unrecognized contents at {unknown}. Review manually.";
        bool busy = running();
        if (busy) detail += ". Close the game before making changes.";
        return new(state, data.Env, detail, busy || unknown is not null, data.Fingerprint, true);
    }

    public ProbeStatus Inspect(string path)
    {
        ProbeEnvironment? env = null;
        bool gameFound = false;
        try
        {
            string root = ProbeEnvironment.GameRoot(path);
            gameFound = true;
            env = ProbeEnvironment.DetectLoader(root);
            CheckPending(env);
            return Describe(Read(env));
        }
        catch (Exception e) when (IsInspectionError(e))
        { return new(ProbeState.Unknown, env, e.Message, true, "", gameFound); }
    }

    static bool IsInspectionError(Exception e) => e is IOException or InvalidDataException or UnauthorizedAccessException
        or ArgumentException or NotSupportedException or System.ComponentModel.Win32Exception or InvalidOperationException;

    static void CheckPending(ProbeEnvironment env)
    {
        if (ProbePath.Read(env.Pending) is { } marker)
            throw new IOException($"Unfinished Console Probe operation. Inspect {env.Pending} and recover manually.\n{Encoding.UTF8.GetString(marker)}");
    }

    public string Apply(ProbeStatus confirmed, ProbeAction action)
    {
        if (!confirmed.Allows(action) || confirmed.Environment is not { } env) throw new IOException("Operation unavailable.");
        string key = Hash(Encoding.UTF8.GetBytes(env.Win64.ToUpperInvariant()));
        using var mutex = new Mutex(false, @"Global\RS2ConsoleProbe-" + key);
        bool held;
        try { held = mutex.WaitOne(0); } catch (AbandonedMutexException) { held = true; }
        if (!held) throw new IOException($"Another Console Probe operation is active at {env.Win64}.");
        try
        {
            CheckPending(env);
            var data = Read(ProbeEnvironment.Detect(env.Game));
            var now = Describe(data);
            if (!now.Allows(action) || now.Fingerprint != confirmed.Fingerprint)
                throw new IOException("Installation changed since confirmation. Review the refreshed state.");
            void Verify(Inventory expected)
            {
                if (running()) throw new IOException("Game is running. Close it before continuing.");
                var current = Read(ProbeEnvironment.Detect(env.Game));
                if (current.Fingerprint != expected.Fingerprint)
                    throw new IOException($"Installation changed during the operation at {env.Mods}.");
            }
            return ProbeTransaction.Execute(data, action, Verify, afterChange);
        }
        finally { mutex.ReleaseMutex(); }
    }
}
