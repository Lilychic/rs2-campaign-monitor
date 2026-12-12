namespace RS2Monitor;

internal static class DistributionPaths
{
    // The product AppHost sits beside config.json. SDK build/run outputs also have
    // their own data directory. Never search the working directory for either file.
    static string Root { get; } = GetRoot();

    static string GetRoot()
    {
        var process = Environment.ProcessPath;
        if (process is not null && Path.GetFileName(process).Equals("RS2Monitor.exe", StringComparison.OrdinalIgnoreCase))
            return Path.GetDirectoryName(process)!;

        // When dotnet hosts the DLL directly, its own executable is in the runtime.
        var managed = new DirectoryInfo(AppContext.BaseDirectory);
        return managed.Name.Equals("app", StringComparison.OrdinalIgnoreCase)
            ? managed.Parent!.FullName : managed.FullName;
    }

    public static string Config => Path.Combine(Root, "config.json");
    public static string ConsoleProbeScripts => Path.Combine(Root, "mod", "RS2ConsoleProbe", "scripts");
    public static string QuestEventIndex => Path.Combine(Root, "data", "quest-event-index.json");
}
