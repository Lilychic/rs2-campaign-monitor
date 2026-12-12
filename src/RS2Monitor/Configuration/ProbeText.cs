using System.Text;
using System.Text.RegularExpressions;

namespace RS2Monitor;

// Only edit text that round-trips exactly. Keep the original BOM and individual line separators.
internal sealed class ProbeText
{
    static readonly UTF8Encoding Utf8 = new(false, true);
    readonly byte[] bom;
    public string Value { get; }
    public bool HasBom => bom.Length != 0;

    public ProbeText(byte[] bytes)
    {
        // The UE4SS readers do not establish UTF-16/32 support. A lossless decode alone is insufficient.
        bom = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? Encoding.UTF8.GetPreamble() : [];
        Value = Utf8.GetString(bytes, bom.Length, bytes.Length - bom.Length);
        if (Value.Any(c => char.IsControl(c) && c is not ('\t' or '\n' or '\r')) ||
            !Encode(Value).AsSpan().SequenceEqual(bytes))
            throw new InvalidDataException("Unknown text encoding. Review the file manually.");
    }

    public byte[] Encode(string value) => [.. bom, .. Utf8.GetBytes(value)];
}

internal sealed class ProbeLoadOrder
{
    const string Entry = "RS2ConsoleProbe : 1";
    readonly ProbeText text;
    readonly List<(string Line, string End)> lines = [];
    readonly int insertion;
    int target = -1, flagIndex;
    public bool? Enabled { get; private set; }
    static readonly Regex Row = new(@"^\s*(?<name>[^:;#]+?)\s*:\s*[01][ \t]*(?:[;#].*)?$");
    static readonly Regex ManagedRow = new(@"^ *(?:RS2ConsoleProbe|RS2GenerationDebug) *: *(?<flag>[01]) *\z");

    public ProbeLoadOrder(byte[] bytes)
    {
        text = new(bytes);
        int keybinds = -1;
        bool sawLegacy = false;
        foreach (Match line in Regex.Matches(text.Value, @"([^\r\n]*)(\r\n|\r|\n|$)"))
        {
            if (line.Length == 0) continue;
            var value = line.Groups[1].Value;
            int index = lines.Count;
            if (line.Groups[2].Value == "\r")
                throw new InvalidDataException("Standalone CR in mods.txt. UE4SS reads LF-delimited lines.");
            if (value.StartsWith('\uFEFF'))
                throw new InvalidDataException($"Unexpected additional BOM on line {index + 1} of mods.txt.");
            lines.Add((value, line.Groups[2].Value));
            var trimmed = value.TrimStart();
            if (trimmed.Length == 0 || trimmed[0] is ';' or '#') continue;
            var row = Row.Match(value);
            if (!row.Success) throw new InvalidDataException($"Unrecognized mods.txt entry on line {index + 1}.");
            var name = row.Groups["name"].Value.Trim();
            if (name.Length == 0 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.EndsWith('.') || name.Contains('~'))
                throw new InvalidDataException($"Ambiguous mod name on line {index + 1} of mods.txt.");
            // Use loose spelling only to locate potential aliases, never to authorize an edit.
            var compact = Regex.Replace(name, @"[\s\uFEFF]", "");
            if (keybinds < 0 && compact.Equals("Keybinds", StringComparison.OrdinalIgnoreCase)) keybinds = index;
            bool legacy = compact.Equals("RS2GenerationDebug", StringComparison.OrdinalIgnoreCase);
            if (!legacy && !compact.Equals("RS2ConsoleProbe", StringComparison.OrdinalIgnoreCase)) continue;
            var managed = ManagedRow.Match(value);
            if (!managed.Success || index == 0 && text.HasBom)
                throw new InvalidDataException($"Ambiguous managed entry on line {index + 1} of mods.txt. Review manually.");
            var flag = managed.Groups["flag"];
            if (legacy)
            {
                if (sawLegacy || flag.Value != "0")
                    throw new InvalidDataException("Duplicate or enabled RS2GenerationDebug in mods.txt. Review manually.");
                sawLegacy = true;
                continue;
            }
            if (target >= 0) throw new InvalidDataException("Duplicate RS2ConsoleProbe entries in mods.txt.");
            target = index;
            flagIndex = flag.Index;
            Enabled = flag.Value == "1";
        }
        insertion = keybinds >= 0 ? keybinds : lines.Count;
        // Insert before an unterminated final line so its bytes and terminator survive.
        if (insertion == lines.Count && insertion > 0 && lines[^1].End == "") insertion--;
        if (text.HasBom && insertion == 0)
            throw new InvalidDataException("Cannot safely insert before the first line of BOM-prefixed mods.txt.");
    }

    public byte[] Edit(bool remove)
    {
        var result = lines.ToList();
        if (target >= 0)
        {
            var (line, end) = result[target];
            if (!remove) result[target] = (line.Remove(flagIndex, 1).Insert(flagIndex, "1"), end);
            else result.RemoveAt(target);
        }
        else if (!remove)
        {
            var newline = result.Skip(insertion).Concat(result).FirstOrDefault(l => l.End.Length > 0).End ?? "\r\n";
            result.Insert(insertion, (Entry, newline));
        }
        return text.Encode(string.Concat(result.Select(l => l.Line + l.End)));
    }
}
