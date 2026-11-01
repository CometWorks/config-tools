using System.Diagnostics;
using System.Text;
using System.Text.Json;
using CometWorks.ConfigTools;

namespace Pulsar.Config;

internal sealed record SteamSettings(string Mode, string? Root, bool Pending = false);

internal static class SteamIntegration
{
    internal static string ToolId(string target) => "pulsar-" + Files.HashText(OperatingSystem.IsWindows() ? target.ToUpperInvariant() : target)[..16];
    internal static string Registration(string root, string target) => Path.Combine(root, "compatibilitytools.d", ToolId(target) + ".vdf");
    internal static string Launcher => "PulsarCompat" + (OperatingSystem.IsWindows() ? ".exe" : "");
    internal static readonly string[] OwnedFiles = ["dotnet-runtime", "toolmanifest.vdf", "PulsarCompat", "PulsarCompat.exe"];
    internal static readonly string[] MappingPath = ["InstallConfigStore", "Software", "Valve", "Steam", "CompatToolMapping"];

    internal static SteamSettings Read(string receipt)
    {
        if (!File.Exists(receipt)) return new("launch-options", null);
        using var json = JsonDocument.Parse(File.ReadAllBytes(receipt));
        var value = json.RootElement;
        return new(value.TryGetProperty("integration", out var mode) ? mode.GetString()! : "launch-options",
            value.TryGetProperty("steamRoot", out var root) ? root.GetString() : null,
            value.TryGetProperty("pendingSteam", out var pending) && pending.GetBoolean());
    }

    internal static SteamSettings Resolve(Options options, string receipt)
    {
        var saved = Read(receipt);
        string mode = options.Integration == "auto" ? saved.Mode : options.Integration;
        if (mode is not ("launch-options" or "compat-tool")) throw new SetupError("Unknown Steam integration mode.");
        string? root = mode == "compat-tool" ? options.SteamRoot ?? saved.Root : saved.Root;
        if (mode == "compat-tool")
        {
            root ??= Prerequisites.SteamRoots().FirstOrDefault(p => Directory.Exists(Path.Combine(p, "config")) && !IsFlatpak(p));
            if (root is null || !Directory.Exists(Path.Combine(root, "config")))
                throw new SetupError("Choose your Steam client folder (containing config). Start Steam once first.");
            root = Files.RealPath(root);
            if (IsFlatpak(root)) throw new SetupError("Flatpak Steam needs a sandbox-compatible Pulsar extension. Select a native Steam installation.");
            if (saved.Root is not null && !Files.RealPath(saved.Root).Equals(root, Files.Comparison)
                && (saved.Pending || Files.Exists(Registration(saved.Root, Files.InstallPath(options.Target)))))
                throw new SetupError("Uninstall this installation's Steam integration before moving it to a different Steam client.");
        }
        return new(mode, root, mode == "compat-tool" || saved.Mode == "compat-tool" || saved.Pending);
    }
    private static bool IsFlatpak(string root) => Files.RealPath(root).Contains("/.var/app/com.valvesoftware.Steam/", StringComparison.Ordinal);

    internal static string Manifest(string target) => "\"compatibilitytools\"\n{\n\"compat_tools\"\n{\n"
        + SteamVdf.Quote(ToolId(target)) + "\n{\n\"install_path\" " + SteamVdf.Quote(target)
        + "\n\"display_name\" " + SteamVdf.Quote("Pulsar (" + Path.GetFileName(target) + ")")
        + "\n\"from_oslist\" \"windows\"\n\"to_oslist\" \"" + (OperatingSystem.IsWindows() ? "windows" : "linux") + "\"\n}\n}\n}\n";

    internal static string ToolManifest => "\"manifest\"\n{\n\"version\" \"2\"\n\"commandline\" \"/" + Launcher + " %verb%\"\n}\n";

    internal static bool Owns(string path, string target)
    {
        if (!Files.Exists(path)) return false;
        if (new FileInfo(path).LinkTarget is not null || !File.Exists(path)) return false;
        var node = new SteamVdf(File.ReadAllText(path)).Find("compatibilitytools", "compat_tools", ToolId(target), "install_path");
        return node?.Value is string value && Files.FullPath(value).Equals(target, Files.Comparison);
    }

    internal static void StageLauncher(string stage)
    {
        using var input = typeof(SteamIntegration).Assembly.GetManifestResourceStream("PulsarCompat")
            ?? throw new SetupError("Bundled Steam compatibility launcher is missing.");
        string path = Path.Combine(stage, Launcher);
        using (var output = File.Create(path)) input.CopyTo(output);
        if (OperatingSystem.IsLinux()) File.SetUnixFileMode(path, (UnixFileMode)493);
        Files.Write(Path.Combine(stage, "toolmanifest.vdf"), Encoding.UTF8.GetBytes(ToolManifest));
    }

    internal static bool SteamRunning()
    {
        foreach (var process in Process.GetProcessesByName("steam"))
        {
            using (process) if (!process.HasExited) return true;
        }
        return false;
    }

    internal static async Task RestartAndApply(Options options, CancellationToken token)
    {
        var installer = new Installer(options, _ => { });
        var settings = Read(installer.Receipt);
        if (settings.Root is null) throw new SetupError("No Steam installation was recorded.");
        token.ThrowIfCancellationRequested();
        bool wasRunning = SteamRunning();
        try
        {
            if (wasRunning)
            {
                using var shutdown = Process.Start(SteamCommand(settings.Root, "-shutdown"))
                    ?? throw new SetupError("Steam could not be asked to close.");
                for (int i = 0; SteamRunning(); i++)
                {
                    if (i >= 120) throw new SetupError("Steam is still running. Close games and Steam, then try Apply Steam setup again.");
                    await Task.Delay(500, CancellationToken.None);
                }
            }
            token.ThrowIfCancellationRequested();
            Apply(options);
        }
        finally
        {
            // Even a failed edit should leave a previously running Steam available again.
            if (wasRunning && !SteamRunning()) Process.Start(SteamCommand(settings.Root))?.Dispose();
        }
    }

    internal static ProcessStartInfo SteamCommand(string root, params string[] args)
    {
        var command = new ProcessStartInfo(OperatingSystem.IsWindows() ? Path.Combine(root, "steam.exe") : Prerequisites.SteamExecutable)
        { UseShellExecute = false };
        foreach (string arg in args) command.ArgumentList.Add(arg);
        return command;
    }

    internal static void Apply(Options options) => Apply(new Installer(options, _ => { }));

    internal static void Apply(Installer installer, Func<bool>? isSteamRunning = null)
    {
        isSteamRunning ??= SteamRunning;
        using var operation = Files.Lock(installer.StateDir);
        if (isSteamRunning()) throw new SetupError("Close Steam before applying its settings. Steam overwrites config.vdf when it exits.");
        var settings = Read(installer.Receipt);
        if (settings.Root is null) throw new SetupError("No Steam installation was recorded.");
        string path = Path.Combine(settings.Root, "config", "config.vdf");
        byte[] before = File.ReadAllBytes(path);
        string text = Encoding.UTF8.GetString(before);
        string tool = ToolId(installer.Target);
        using var receipt = JsonDocument.Parse(File.ReadAllBytes(installer.Receipt));
        bool install = receipt.RootElement.GetProperty("installed").GetBoolean() && settings.Mode == "compat-tool";
        string game = receipt.RootElement.GetProperty("game").GetString() == "se2" ? "1133870" : "244850";
        if (install && (!Installer.Modern(installer.Target) || !Owns(Registration(settings.Root, installer.Target), installer.Target)))
            throw new SetupError("Repair the Pulsar installation and Steam registration before applying its settings.");
        var previous = receipt.RootElement.TryGetProperty("previousSteamMappings", out var savedMappings)
            ? JsonSerializer.Deserialize<Dictionary<string, string?>>(savedMappings.GetRawText())! : new Dictionary<string, string?>();
        foreach (string app in new[] { "244850", "1133870" })
        {
            string[] entry = [.. MappingPath, app];
            var vdf = new SteamVdf(text);
            if (install && app == game)
            {
                if (vdf.Find([.. entry, "name"])?.Value != tool)
                    previous[app] = vdf.Find(entry) is { } old ? vdf.Body(old) : null;
                text = vdf.Set(entry, $"\"name\" {SteamVdf.Quote(tool)}\n\"config\" \"\"\n\"priority\" \"250\"");
            }
            else if (!install && vdf.Find([.. entry, "name"])?.Value == tool)
            {
                string? old = previous.GetValueOrDefault(app);
                if (old is not null) _ = new SteamVdf("\"previous\" {" + old + "}");
                text = vdf.Set(entry, old ?? "", remove: old is null);
                previous.Remove(app);
            }
        }
        var writes = new Dictionary<string, byte[]> { [path] = Encoding.UTF8.GetBytes(text) };
        var originals = new Dictionary<string, byte[]> { [path] = before };
        if (install)
        {
            string users = Path.Combine(settings.Root, "userdata");
            if (Directory.Exists(users))
                foreach (string user in Directory.EnumerateDirectories(users))
                {
                    string local = Path.Combine(user, "config", "localconfig.vdf");
                    if (!File.Exists(local)) continue;
                    byte[] localBefore = File.ReadAllBytes(local);
                    string userText = Encoding.UTF8.GetString(localBefore);
                    string[] launchPath = ["UserLocalConfigStore", "Software", "Valve", "Steam", "apps", game, "LaunchOptions"];
                    var document = new SteamVdf(userText);
                    string? launch = document.Find(launchPath)?.Value;
                    if (launch is null) continue;
                    string executable = Path.Combine(installer.Target, Installer.Launcher(game == "1133870" ? "se2" : "se1"));
                    foreach (string prefix in new[] { Files.Quote(executable), "\"" + executable + "\"", executable }.Distinct())
                    {
                        string start = prefix + " %command%";
                        if (launch == start || launch.StartsWith(start + " ", StringComparison.Ordinal))
                        { originals[local] = localBefore; writes[local] = Encoding.UTF8.GetBytes(document.SetValue(launchPath, launch[start.Length..].TrimStart())); break; }
                    }
                }
        }
        // config.vdf was read before computing edits; recheck that snapshot, too.
        if (!originals[path].SequenceEqual(before)) throw new SetupError("Steam settings changed during setup. Try again with Steam closed.");
        var state = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(receipt.RootElement.GetRawText())!;
        state["pendingSteam"] = JsonSerializer.SerializeToElement(false);
        state["previousSteamMappings"] = JsonSerializer.SerializeToElement(previous);
        writes[installer.Receipt] = JsonSerializer.SerializeToUtf8Bytes(state);
        originals[installer.Receipt] = File.ReadAllBytes(installer.Receipt);
        var applied = new List<string>();
        try
        {
            foreach (var (file, bytes) in writes)
            {
                if (isSteamRunning() || !File.ReadAllBytes(file).SequenceEqual(originals[file]))
                    throw new SetupError("Steam settings changed during setup. Close Steam and try again.");
                if (originals[file].SequenceEqual(bytes)) continue;
                Files.Write(file + ".pulsar.bak", originals[file]);
                applied.Add(file);
                Files.Write(file, bytes);
            }
        }
        catch
        {
            foreach (string file in applied.AsEnumerable().Reverse()) Files.Write(file, originals[file]);
            throw;
        }
    }
}
