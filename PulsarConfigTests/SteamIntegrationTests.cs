using System.Formats.Tar;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Pulsar.Config;
using Xunit;

namespace PulsarConfigTests;

public sealed class SteamIntegrationTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "pulsar-steam-" + Guid.NewGuid().ToString("N"));
    private readonly Options options;
    private readonly Installer installer;
    private readonly string steam;
    private int runtimeInstalls;

    public SteamIntegrationTests()
    {
        steam = Path.Combine(root, "Steam with spaces");
        Directory.CreateDirectory(Path.Combine(steam, "config"));
        File.WriteAllText(Path.Combine(steam, "config", "config.vdf"), "\"InstallConfigStore\" { \"Software\" { \"Valve\" { \"Steam\" { // keep comment\n\"OtherSetting\" \"keep me\" } } } }");
        string archive = Path.Combine(root, OperatingSystem.IsWindows() ? "release.zip" : "release.tar.gz");
        var files = Installer.Required.Concat(Installer.Se2Required).Distinct().ToArray();
        if (OperatingSystem.IsWindows())
        {
            using var zip = ZipFile.Open(archive, ZipArchiveMode.Create);
            foreach (string file in files) { using var writer = new StreamWriter(zip.CreateEntry(file).Open()); writer.Write("program"); }
        }
        else
        {
            using var gzip = new GZipStream(File.Create(archive), CompressionMode.Compress);
            using var tar = new TarWriter(gzip);
            foreach (string file in files)
            { using var input = new MemoryStream(Encoding.UTF8.GetBytes("program")); tar.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, file) { DataStream = input }); }
        }
        options = new Options { Target = Path.Combine(root, "Pulsar's folder"), Archive = archive, Game = "se1", Integration = "compat-tool", SteamRoot = steam };
        installer = new Installer(options, _ => { }, Path.Combine(root, "state"), Path.Combine(root, "shortcut"))
        {
            InstallRuntime = (destination, _, token) =>
            {
                token.ThrowIfCancellationRequested(); runtimeInstalls++;
                Directory.CreateDirectory(Path.Combine(destination, "shared", "Microsoft.NETCore.App", "10.0.0"));
                File.WriteAllText(Path.Combine(destination, OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet"), "runtime");
                return Task.CompletedTask;
            },
        };
    }
    public void Dispose() => Directory.Delete(root, true);
    private string Registration => SteamIntegration.Registration(steam, options.Target);
    private string Config => Path.Combine(steam, "config", "config.vdf");
    private string? Mapping(string app) => new SteamVdf(File.ReadAllText(Config)).Find([.. SteamIntegration.MappingPath, app, "name"])?.Value;

    [Fact]
    public async Task Compat_lifecycle_registers_selects_preserves_choice_and_cleans_only_owned_mappings()
    {
        await installer.Run("install");
        Assert.True(SteamIntegration.Owns(Registration, options.Target));
        Assert.True(File.Exists(Path.Combine(options.Target, SteamIntegration.Launcher)));
        Assert.Contains("%verb%", File.ReadAllText(Path.Combine(options.Target, "toolmanifest.vdf")));
        Assert.True(SteamIntegration.Read(installer.Receipt).Pending);
        Assert.Null(Mapping("244850")); // Installation never writes a running client's settings.
        string local = Path.Combine(steam, "userdata", "123", "config", "localconfig.vdf");
        Directory.CreateDirectory(Path.GetDirectoryName(local)!);
        File.WriteAllText(local, "\"UserLocalConfigStore\" { \"Software\" { \"Valve\" { \"Steam\" { \"apps\" { \"244850\" { \"LaunchOptions\" "
            + SteamVdf.Quote(installer.LaunchOptions + " -nosplash -profile \"My profile\"") + " \"Other\" \"keep\" } } } } } }");
        SteamIntegration.Apply(installer, () => false);
        Assert.Equal(SteamIntegration.ToolId(options.Target), Mapping("244850"));
        Assert.Null(Mapping("1133870"));
        Assert.Contains("// keep comment", File.ReadAllText(Config));
        Assert.Contains("keep me", File.ReadAllText(Config));
        Assert.False(SteamIntegration.Read(installer.Receipt).Pending);
        Assert.Equal("-nosplash -profile \"My profile\"", new SteamVdf(File.ReadAllText(local))
            .Find("UserLocalConfigStore", "Software", "Valve", "Steam", "apps", "244850", "LaunchOptions")?.Value);
        Assert.True(File.Exists(local + ".pulsar.bak"));
        options.Integration = "auto"; options.SteamRoot = null;
        await installer.Run("update");
        Assert.Equal("compat-tool", installer.Integration.Mode);
        Assert.Equal(2, runtimeInstalls);
        var config = new SteamVdf(File.ReadAllText(Config));
        File.WriteAllText(Config, config.Set([.. SteamIntegration.MappingPath, "1133870"], "\"name\" \"another-tool\""));
        await installer.Run("uninstall");
        Assert.False(File.Exists(Registration));
        Assert.False(File.Exists(Path.Combine(options.Target, SteamIntegration.Launcher)));
        Assert.False(Directory.Exists(Path.Combine(options.Target, "dotnet-runtime")));
        SteamIntegration.Apply(installer, () => false);
        Assert.Null(Mapping("244850"));
        Assert.Equal("another-tool", Mapping("1133870"));
    }

    [Fact]
    public async Task Uninstall_restores_previous_steam_tool_even_after_a_pulsar_update()
    {
        var original = new SteamVdf(File.ReadAllText(Config));
        File.WriteAllText(Config, original.Set([.. SteamIntegration.MappingPath, "244850"], "\"name\" \"proton-custom\" \"config\" \"user options\" \"priority\" \"75\""));
        await installer.Run("install");
        SteamIntegration.Apply(installer, () => false);
        Assert.Equal(SteamIntegration.ToolId(options.Target), Mapping("244850"));
        options.Integration = "auto";
        await installer.Run("update");
        SteamIntegration.Apply(installer, () => false);
        await installer.Run("uninstall");
        SteamIntegration.Apply(installer, () => false);
        var restored = new SteamVdf(File.ReadAllText(Config));
        Assert.Equal("proton-custom", Mapping("244850"));
        Assert.Equal("user options", restored.Find([.. SteamIntegration.MappingPath, "244850", "config"])?.Value);
        Assert.Equal("75", restored.Find([.. SteamIntegration.MappingPath, "244850", "priority"])?.Value);
    }

    [Fact]
    public async Task Changing_to_launch_options_removes_owned_registration_and_keeps_profiles()
    {
        await installer.Run("install");
        File.WriteAllText(Path.Combine(options.Target, "notes.txt"), "keep");
        options.Integration = "launch-options";
        await installer.Run("update");
        Assert.False(File.Exists(Registration));
        Assert.False(Directory.Exists(Path.Combine(options.Target, "dotnet-runtime")));
        Assert.Equal("keep", File.ReadAllText(Path.Combine(options.Target, "notes.txt")));
        Assert.True(SteamIntegration.Read(installer.Receipt).Pending);
    }

    [Fact]
    public async Task Failed_registration_rolls_back_program_receipt_and_registration()
    {
        await installer.Run("install");
        byte[] receipt = File.ReadAllBytes(installer.Receipt), manifest = File.ReadAllBytes(Registration);
        File.WriteAllText(Path.Combine(options.Target, "notes.txt"), "keep");
        installer.Write = (path, bytes) => { if (path == Registration) throw new IOException("Fixture failure"); Files.Write(path, bytes); };
        await Assert.ThrowsAsync<IOException>(() => installer.Run("update"));
        Assert.Equal(receipt, File.ReadAllBytes(installer.Receipt));
        Assert.Equal(manifest, File.ReadAllBytes(Registration));
        Assert.Equal("keep", File.ReadAllText(Path.Combine(options.Target, "notes.txt")));
    }

    [Fact]
    public async Task Cancelled_runtime_download_and_unrelated_registration_leave_install_untouched()
    {
        installer.InstallRuntime = (_, _, _) => throw new OperationCanceledException();
        await Assert.ThrowsAsync<OperationCanceledException>(() => installer.Run("install"));
        Assert.False(Directory.Exists(options.Target));
        Directory.CreateDirectory(Path.GetDirectoryName(Registration)!);
        File.WriteAllText(Registration, "\"compatibilitytools\" {} ");
        await Assert.ThrowsAsync<SetupError>(() => installer.Run("install"));
        Assert.False(Directory.Exists(options.Target));
    }

    [Fact]
    public async Task Steam_settings_are_not_written_while_running_or_when_malformed()
    {
        await installer.Run("install");
        byte[] before = File.ReadAllBytes(Config);
        Assert.Throws<SetupError>(() => SteamIntegration.Apply(installer, () => true));
        Assert.Equal(before, File.ReadAllBytes(Config));
        File.WriteAllText(Config, "\"InstallConfigStore\" { broken");
        Assert.Throws<SetupError>(() => SteamIntegration.Apply(installer, () => false));
        Assert.Equal("\"InstallConfigStore\" { broken", File.ReadAllText(Config));
        Assert.True(SteamIntegration.Read(installer.Receipt).Pending);
    }

    [Theory]
    [InlineData("244850", "SpaceEngineers.exe", "Interim")]
    [InlineData("1133870", "SpaceEngineers2.exe", "Modern")]
    public void Steam_launcher_uses_exact_app_id_and_preserves_argument_boundaries(string app, string binary, string launcher)
    {
        var start = Pulsar.Compat.Program.Command(options.Target, ["waitforexitandrun", "/game path/" + binary, "-profile", "My profile", "-nosplash"], key => key == "SteamAppId" ? app : null)!;
        Assert.Equal(Path.Combine(options.Target, launcher + (OperatingSystem.IsWindows() ? ".exe" : ".bin")), start.FileName);
        Assert.Equal(new[] { "-noUpdate", "/game path/" + binary, "-profile", "My profile", "-nosplash" }, start.ArgumentList);
        Assert.Equal(Path.Combine(options.Target, "dotnet-runtime"), start.Environment["DOTNET_ROOT"]);
        Assert.Null(Pulsar.Compat.Program.Command(options.Target, ["run", "C:\\game\\d3ddriverquery64.exe"], _ => app));
        Assert.Null(Pulsar.Compat.Program.Command(options.Target, ["run", "SteamService.exe"], key => key == "STEAM_COMPAT_APP_ID" ? app : null));
        Assert.Throws<ArgumentException>(() => Pulsar.Compat.Program.Command(options.Target, ["run", binary], _ => "999244850"));
    }

    [Theory]
    [InlineData("{ missing")]
    [InlineData("\"A\" { \"B\" \"x\" \"b\" \"y\" }")]
    public void Vdf_rejects_malformed_or_ambiguous_edits(string value)
    {
        Assert.Throws<SetupError>(() => new SteamVdf(value).Set(["A", "B"], ""));
    }

    [Theory]
    [InlineData("linux-x64", ".tar.gz")]
    [InlineData("win-x64", ".zip")]
    public void Runtime_metadata_selects_runtime_instead_of_apphost_pack(string rid, string suffix)
    {
        using var metadata = JsonDocument.Parse(JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["latest-runtime"] = "10.0.14",
            ["releases"] = new[] { new { runtime = new { version = "10.0.14", files = new[]
            {
                new { rid, name = "dotnet-apphost-pack-" + rid + suffix },
                new { rid, name = "dotnet-runtime-" + rid + ".exe" },
                new { rid, name = "dotnet-runtime-" + rid + suffix },
            } } } },
        }));
        Assert.Equal("dotnet-runtime-" + rid + suffix, PortableRuntime.SelectAsset(metadata.RootElement, rid).GetProperty("name").GetString());
    }

    [Theory]
    [InlineData("/absolute")]
    [InlineData("../outside")]
    [InlineData("shared/link")]
    public void Runtime_extraction_rejects_unsafe_archive_members(string name)
    {
        string archive = Path.Combine(root, "unsafe.tar.gz");
        using (var gzip = new GZipStream(File.Create(archive), CompressionMode.Compress))
        using (var tar = new TarWriter(gzip))
            tar.WriteEntry(name.EndsWith("link") ? new PaxTarEntry(TarEntryType.SymbolicLink, name) { LinkName = "../../outside" } : new PaxTarEntry(TarEntryType.RegularFile, name));
        Assert.Throws<SetupError>(() => PortableRuntime.Extract(archive, Path.Combine(root, "runtime")));
    }
}
