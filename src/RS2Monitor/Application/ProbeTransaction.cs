using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;
using Inventory = RS2Monitor.ConsoleProbeManager.Inventory;
using static RS2Monitor.ConsoleProbeManager;

namespace RS2Monitor;

internal static class ProbeTransaction
{
    // GameRoot has checked the drive and normalized the game folder. The verbatim prefix
    // bypasses DOS parsing, so only ordinary directory names may cross this boundary.
    internal static string Win32DirectoryPath(string path)
    {
        if (path.Length < 4 || !char.IsAsciiLetter(path[0]) || path[1] != ':' || path[2] != '\\')
            throw new IOException($"Expected a local drive-absolute directory path: {path}");

        var invalidChars = Path.GetInvalidFileNameChars();
        foreach (string part in path[3..].Split('\\'))
        {
            if (part.Length == 0 || part.EndsWith('.') || part.EndsWith(' ') || part.IndexOfAny(invalidChars) >= 0 ||
                Regex.IsMatch(part, @"\A(?:CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|(?:COM|LPT)[1-9¹²³]) *(?:\.|\z)",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                throw new IOException($"Invalid directory component in {path}");
        }
        if (path != Path.GetFullPath(path)) throw new IOException($"Expected a normalized directory path: {path}");
        return @"\\?\" + path;
    }

    const uint deleteAccess = 0x10000;
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    static extern SafeFileHandle CreateFileW(string name, uint access, FileShare share, IntPtr security,
        uint mode, uint flags, IntPtr template);

    static IOException Error(string api, string path, int code)
    {
        var cause = new Win32Exception(code);
        return new IOException($"{api} failed for {path} (Win32 error {code}): {cause.Message}", cause);
    }

    internal static SafeFileHandle OpenDirectory(string path, FileShare share, bool removable = false)
    {
        const uint listDirectory = 0x1, backupSemantics = 0x02000000, openReparsePoint = 0x00200000;
        var handle = CreateFileW(Win32DirectoryPath(path), removable ? listDirectory | deleteAccess : listDirectory,
            share, IntPtr.Zero, 3, backupSemantics | openReparsePoint, IntPtr.Zero);
        int error = Marshal.GetLastPInvokeError();
        if (!handle.IsInvalid) return handle;
        handle.Dispose();
        throw Error(nameof(CreateFileW), path, error);
    }

    // FILE_LIST_DIRECTORY participates in sharing checks on the directory itself.
    sealed class Directories : IDisposable
    {
        readonly Dictionary<string, SafeFileHandle> handles = new(StringComparer.OrdinalIgnoreCase);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
        static extern bool CreateDirectoryW(string name, IntPtr security);
        [DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
        static extern bool SetFileInformationByHandle(SafeFileHandle file, int infoClass, ref uint flags, uint size);

        public void Pin(string path, bool removable = false)
        {
            if (handles.ContainsKey(path)) return;
            if (Path.GetDirectoryName(path) is not string parent) return; // The drive root cannot be renamed.
            Pin(parent);
            ProbePath.Require(path, true);
            handles.Add(path, OpenDirectory(path, FileShare.ReadWrite, removable));
            ProbePath.Require(path, true);
        }

        public void Create(string path, bool removable = false)
        {
            Pin(Path.GetDirectoryName(path)!);
            if (!CreateDirectoryW(Win32DirectoryPath(path), IntPtr.Zero))
                throw Error(nameof(CreateDirectoryW), path, Marshal.GetLastPInvokeError());
            Pin(path, removable);
        }

        public void RemoveEmpty(string path)
        {
            // Delete this specific empty directory while it is still pinned. The kernel rejects nonempty directories.
            var handle = handles[path];
            const int fileDispositionInfoEx = 21;
            const uint delete = 0x1, posixSemantics = 0x2;
            uint flags = delete | posixSemantics;
            if (!SetFileInformationByHandle(handle, fileDispositionInfoEx, ref flags, sizeof(uint)))
                throw Error(nameof(SetFileInformationByHandle), path, Marshal.GetLastPInvokeError());
            handles.Remove(path);
            handle.Dispose();
        }

        public void CheckDirectoryRemoval(string archive, bool nested)
        {
            // The pinned paths exclude reparse points (including volume mounts). Exercise the
            // child/parent sequence on this volume before touching the installation.
            string parent = Path.Combine(archive, "directory-check");
            Create(parent, removable: true);
            const FileShare sharing = FileShare.ReadWrite | FileShare.Delete;
            using var parentReader = OpenDirectory(parent, sharing);
            string child = Path.Combine(parent, "child");
            if (nested) Create(child, removable: true);
            using var childReader = nested ? OpenDirectory(child, sharing) : null;
            if (nested) CheckUnlink(child);
            CheckUnlink(parent);
            // Rollback may need the same names before the independent readers close.
            Create(parent, removable: true);
            if (nested)
            {
                Create(child, removable: true);
                CheckUnlink(child);
            }
            CheckUnlink(parent);

            void CheckUnlink(string path)
            {
                RemoveEmpty(path);
                if (ProbePath.Exists(path, true)) throw new IOException($"Directory name still present after removal: {path}");
            }
        }

        public void Dispose() { foreach (var handle in handles.Values) handle.Dispose(); }
    }

    static void WriteNew(string path, byte[] bytes)
    {
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        stream.Write(bytes);
        stream.Flush(true);
    }

    // FILE_RENAME_INFO ends with a variable-length UTF-16 name. Keep the source
    // exclusively open through the non-replacing rename so it cannot be swapped.
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct RenameInfo
    {
        public uint ReplaceIfExists;
        public IntPtr RootDirectory;
        public uint FileNameLength;
        public char FirstChar;
    }

    [DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
    static extern bool SetFileInformationByHandle(SafeFileHandle file, int infoClass, IntPtr value, uint size);

    static unsafe void PublishMarker(string archive, string pending, byte[] marker)
    {
        string staged = Path.Combine(Win32DirectoryPath(archive), "pending.tmp");
        const uint genericWrite = 0x40000000, createNew = 1;
        using var file = CreateFileW(staged, genericWrite | deleteAccess, FileShare.None, IntPtr.Zero,
            createNew, 0, IntPtr.Zero);
        int error = Marshal.GetLastPInvokeError();
        if (file.IsInvalid) throw Error(nameof(CreateFileW), staged, error);
        RandomAccess.Write(file, marker, 0);
        RandomAccess.FlushToDisk(file);

        string name = Path.Combine(Win32DirectoryPath(Path.GetDirectoryName(pending)!), Path.GetFileName(pending));
        var buffer = new byte[checked(sizeof(RenameInfo) + name.Length * sizeof(char))];
        fixed (byte* data = buffer)
        {
            var info = (RenameInfo*)data;
            info->ReplaceIfExists = 0;
            info->RootDirectory = IntPtr.Zero;
            info->FileNameLength = (uint)(name.Length * sizeof(char));
            name.AsSpan().CopyTo(new Span<char>(&info->FirstChar, name.Length));
            const int fileRenameInfo = 3;
            if (!SetFileInformationByHandle(file, fileRenameInfo, (IntPtr)data, (uint)buffer.Length))
                throw Error(nameof(SetFileInformationByHandle), pending, Marshal.GetLastPInvokeError());
        }
    }

    // A late writer may win the race after verification. Capture the actual file by rename and
    // compare it again. Both publication and restoration require an empty destination.
    static string? Change(string path, byte[]? before, byte[]? after, string archive, string? restoreFrom = null)
    {
        if (!Same(ProbePath.Read(path), before)) throw new IOException($"External change at {path}.");
        string unique = Path.Combine(archive, Path.GetFileName(path) + "." + Guid.NewGuid().ToString("N"));
        string captured = unique + ".previous", staged = restoreFrom ?? unique + ".new";
        if (restoreFrom is not null && !Same(ProbePath.Read(restoreFrom), after))
            throw new IOException($"Saved file changed at {restoreFrom}. Cannot restore {path}.");
        if (after is not null && restoreFrom is null) WriteNew(staged, after);
        if (before is not null) File.Move(path, captured);
        try
        {
            if (before is not null && !Same(ProbePath.Read(captured), before))
                throw new IOException($"File changed before replacement: {path}. Captured at {captured}.");
            if (after is not null) File.Move(staged, path);
        }
        catch (Exception e)
        {
            if (before is not null)
            {
                try { File.Move(captured, path); }
                catch (Exception restore) { throw new IOException($"Inspect {captured} for {path}. {e.Message} {restore.Message}", restore); }
            }
            throw;
        }
        return before is null ? null : captured;
    }

    public static string Execute(Inventory initial, ProbeAction operation, Action<Inventory> verify, Action<string>? afterChange)
    {
        var env = initial.Env;
        using var dirs = new Directories();
        dirs.Pin(env.Mods);
        // Bridge the process-check / file-change interval. Windows must open the game image to launch it.
        using var gameImage = File.Open(Path.Combine(env.Win64, "Romancing SaGa 2 RotS-Win64.exe"),
            FileMode.Open, FileAccess.Read, FileShare.None);
        bool remove = operation == ProbeAction.Uninstall;
        if (initial.ProbeExists) dirs.Pin(env.Probe, remove);
        if (initial.ScriptsExist) dirs.Pin(env.Scripts, remove);
        verify(initial);
        if (ProbePath.Exists(env.Backups, true)) dirs.Pin(env.Backups); else dirs.Create(env.Backups);
        string archive = Path.Combine(env.Backups, Guid.NewGuid().ToString("N"));
        dirs.Create(archive);
        string original = Path.Combine(archive, "before");
        dirs.Create(original);
        var marker = Encoding.UTF8.GetBytes($"{operation}\nTarget: {env.Probe}\nLoad order: {env.Order}\nBackup: {archive}\n");
        var newOrder = initial.Entries.Edit(remove);
        var expected = initial with { Files = initial.Files.ToArray() };
        var undo = new Stack<Action>();
        bool pending = false;
        void Guard()
        {
            if (!Same(ProbePath.Read(env.Pending), marker)) throw new IOException($"Recovery marker changed at {env.Pending}.");
            verify(expected);
        }

        void SetDirectory(bool scripts, bool create)
        {
            string path = scripts ? env.Scripts : env.Probe;
            if (create) dirs.Create(path, removable: true); else dirs.RemoveEmpty(path);
            expected = scripts ? expected with { ScriptsExist = create } : expected with { ProbeExists = create };
        }

        void EditDirectory(bool scripts, bool create)
        {
            Guard();
            SetDirectory(scripts, create);
            // The deleting handle has closed. Record the inverse before the next Guard
            // checks the namespace, so a reappearing name cannot be adopted during undo.
            undo.Push(() => SetDirectory(scripts, !create));
        }

        void EditFile(int index, byte[]? value)
        {
            bool order = index == Names.Length;
            string path = order ? env.Order : Path.Combine(env.Scripts, Names[index]);
            byte[]? old = order ? expected.Order : expected.Files[index];
            if (Same(old, value)) return;
            void Record(byte[]? bytes)
            {
                if (order) expected = expected with { Order = bytes! }; else expected.Files[index] = bytes;
            }
            Guard();
            var saved = Change(path, old, value, archive);
            Record(value);
            undo.Push(() => { Change(path, value, old, archive, saved); Record(old); });
            afterChange?.Invoke(path);
        }

        try
        {
            bool changeProbe = remove ? initial.ProbeExists : !initial.ProbeExists;
            bool changeScripts = remove ? initial.ScriptsExist : !initial.ScriptsExist;
            if (changeProbe || changeScripts)
                dirs.CheckDirectoryRemoval(archive, nested: changeProbe && changeScripts);
            // Record absences too, so the same backup supports a manual recovery after process termination.
            var plan = new StringBuilder(Encoding.UTF8.GetString(marker));
            plan.AppendLine($"Before: probe directory={initial.ProbeExists}, scripts directory={initial.ScriptsExist}");
            for (int i = 0; i <= Names.Length; i++)
            {
                bool order = i == Names.Length;
                string name = order ? "mods.txt" : Names[i];
                var bytes = order ? initial.Order : initial.Files[i];
                if (bytes is not null) WriteNew(Path.Combine(original, name), bytes);
                plan.AppendLine($"{name}  before={Hash(bytes)}  after={Hash(order ? newOrder : remove ? null : initial.Bundle[i])}");
            }
            WriteNew(Path.Combine(archive, "plan.txt"), Encoding.UTF8.GetBytes(plan.ToString()));
            verify(initial);
            PublishMarker(archive, env.Pending, marker);
            pending = true;
            if (!remove && !expected.ProbeExists) EditDirectory(false, true);
            if (!remove && !expected.ScriptsExist) EditDirectory(true, true);
            if (remove) EditFile(Names.Length, newOrder);
            for (int i = 0; i < Names.Length; i++) EditFile(i, remove ? null : initial.Bundle[i]);
            if (!remove) EditFile(Names.Length, newOrder);
            if (remove && expected.ScriptsExist) EditDirectory(true, false);
            if (remove && expected.ProbeExists) EditDirectory(false, false);
            Guard();
            Change(env.Pending, marker, null, archive);
            return archive;
        }
        catch (Exception failure)
        {
            if (!pending) throw new IOException($"Could not prepare changes to {env.Probe}. Backup: {archive}. {failure.Message}", failure);
            try
            {
                while (undo.Count > 0) { Guard(); undo.Pop()(); }
                Guard();
                Change(env.Pending, marker, null, archive);
            }
            catch (Exception recovery)
            {
                throw new IOException($"Manual recovery required for {env.Probe} and {env.Order}. Backup: {archive}. " +
                    $"Operation: {failure.Message} Recovery: {recovery.Message}", recovery);
            }
            throw new IOException($"Changes rolled back for {env.Probe}. Backup: {archive}. {failure.Message}", failure);
        }
    }
}
