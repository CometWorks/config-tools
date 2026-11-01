using System.Diagnostics;

namespace Pulsar.Compat;

// Steam's version-2 compatibility protocol is shared by both platform launchers.
internal static class Program
{
    private static int Main(string[] args)
    {
        try
        {
            var command = Command(AppContext.BaseDirectory, args, Environment.GetEnvironmentVariable);
            if (command is null) return 0; // Steam's install scripts and graphics probes are not games.
            using var process = Process.Start(command) ?? throw new IOException("Pulsar did not start.");
            process.WaitForExit();
            return process.ExitCode;
        }
        catch (Exception error) { Console.Error.WriteLine(error.Message); return 1; }
    }

    internal static ProcessStartInfo? Command(string root, string[] args, Func<string, string?> environment)
    {
        if (args.Length < 2 || args[0] is not ("run" or "waitforexitandrun"))
            throw new ArgumentException("Expected a Steam run or waitforexitandrun command.");
        string binary = args[1].Replace('\\', '/').Split('/')[^1];
        if (binary.Equals("d3ddriverquery64.exe", StringComparison.OrdinalIgnoreCase)
            || binary.Equals("installscript.vdf", StringComparison.OrdinalIgnoreCase)) return null;
        // Steam omits SteamAppId when invoking its Windows install-script interpreter.
        if (string.IsNullOrEmpty(environment("SteamAppId"))) return null;
        string app = environment("SteamAppId")!;
        string launcher = app switch
        {
            "244850" when binary.Equals("SpaceEngineers.exe", StringComparison.OrdinalIgnoreCase) => "Interim",
            "1133870" when binary.Equals("SpaceEngineers2.exe", StringComparison.OrdinalIgnoreCase) => "Modern",
            _ => throw new ArgumentException("Pulsar supports only Space Engineers 1 (244850) and 2 (1133870)."),
        };
        var start = new ProcessStartInfo(Path.Combine(root, launcher + (OperatingSystem.IsWindows() ? ".exe" : ".bin")))
        { UseShellExecute = false, WorkingDirectory = root };
        start.Environment["DOTNET_ROOT"] = Path.Combine(root, "dotnet-runtime");
        start.Environment["DOTNET_ROOT_X64"] = Path.Combine(root, "dotnet-runtime");
        // Keep configuration beside the installation, matching the editor and existing profiles.
        start.ArgumentList.Add("-noUpdate");
        foreach (string arg in args.Skip(1)) start.ArgumentList.Add(arg);
        return start;
    }
}
