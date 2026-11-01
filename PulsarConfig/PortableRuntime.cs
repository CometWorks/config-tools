using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Pulsar.Config;

internal static class PortableRuntime
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(3) };

    // Resolve the current .NET 10 runtime through Microsoft's release metadata, and verify its SHA-512.
    public static async Task Install(string destination, Action<string> report, CancellationToken token)
    {
        string rid = OperatingSystem.IsWindows() ? "win-x64" : "linux-x64";
        using var metadata = JsonDocument.Parse(await Http.GetStringAsync(
            "https://builds.dotnet.microsoft.com/dotnet/release-metadata/10.0/releases.json", token));
        string version = metadata.RootElement.GetProperty("latest-runtime").GetString()!;
        var asset = SelectAsset(metadata.RootElement, rid);
        string suffix = rid.StartsWith("win-", StringComparison.Ordinal) ? ".zip" : ".tar.gz";
        string url = asset.GetProperty("url").GetString()!, hash = asset.GetProperty("hash").GetString()!;
        var uri = new Uri(url);
        if (uri.Scheme != "https" || uri.Host is not ("builds.dotnet.microsoft.com" or "download.visualstudio.microsoft.com")
            || !Regex.IsMatch(hash, @"\A[0-9a-fA-F]{128}\z")) throw new SetupError("Unexpected .NET runtime download metadata.");
        report($"Downloading private .NET {version} runtime ({rid})…");
        string archive = destination + suffix;
        try
        {
            using (var response = await Http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, token))
            {
                response.EnsureSuccessStatusCode();
                await using var input = await response.Content.ReadAsStreamAsync(token);
                await using var output = File.Create(archive);
                byte[] buffer = new byte[81920];
                long total = 0;
                int count;
                while ((count = await input.ReadAsync(buffer, token)) > 0)
                {
                    total += count;
                    if (total > 128L * 1024 * 1024) throw new SetupError("Runtime download exceeds 128 MiB.");
                    await output.WriteAsync(buffer.AsMemory(0, count), token);
                }
            }
            await using (var input = File.OpenRead(archive))
                if (!Convert.ToHexString(SHA512.HashData(input)).Equals(hash, StringComparison.OrdinalIgnoreCase))
                    throw new SetupError(".NET runtime checksum mismatch. Installation was not changed.");
            Extract(archive, destination, token);
        }
        finally { File.Delete(archive); }
    }

    internal static JsonElement SelectAsset(JsonElement metadata, string rid)
    {
        string version = metadata.GetProperty("latest-runtime").GetString()!;
        string suffix = rid.StartsWith("win-", StringComparison.Ordinal) ? ".zip" : ".tar.gz";
        var runtime = metadata.GetProperty("releases").EnumerateArray().Select(release => release.GetProperty("runtime"))
            .First(value => value.GetProperty("version").GetString() == version);
        return runtime.GetProperty("files").EnumerateArray().Single(file =>
            file.GetProperty("rid").GetString() == rid && file.GetProperty("name").GetString() == "dotnet-runtime-" + rid + suffix);
    }

    internal static void Extract(string archive, string destination, CancellationToken token = default)
    {
        Directory.CreateDirectory(destination);
        long total = 0;
        var names = new HashSet<string>(Files.Comparer);
        string PathFor(string name, long size)
        {
            string[] parts = name.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries).Where(p => p != ".").ToArray();
            if (name.StartsWith('/') || parts.Length == 0 || parts.Any(p => p == ".." || p.Contains(':') || p.Any(char.IsControl))
                || !names.Add(string.Join('/', parts)) || (total = checked(total + size)) > 512L * 1024 * 1024)
                throw new SetupError("Unsafe or oversized .NET runtime archive.");
            string path = Path.Combine(destination, Path.Combine(parts));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            return path;
        }
        if (archive.EndsWith(".zip", StringComparison.Ordinal))
        {
            using var zip = ZipFile.OpenRead(archive);
            foreach (var entry in zip.Entries)
            {
                token.ThrowIfCancellationRequested();
                if (((entry.ExternalAttributes >> 16) & 0xF000) == 0xA000) throw new SetupError("Runtime archive contains a link.");
                string path = PathFor(entry.FullName, entry.Length);
                if (entry.FullName.EndsWith('/')) Directory.CreateDirectory(path);
                else entry.ExtractToFile(path);
            }
        }
        else
        {
            using var gzip = new GZipStream(File.OpenRead(archive), CompressionMode.Decompress);
            using var tar = new TarReader(gzip);
            while (tar.GetNextEntry() is { } entry)
            {
                token.ThrowIfCancellationRequested();
                if (entry.EntryType == TarEntryType.Directory && entry.Name.Trim('.', '/').Length == 0) continue;
                if (entry.EntryType is not (TarEntryType.Directory or TarEntryType.RegularFile or TarEntryType.V7RegularFile))
                    throw new SetupError("Runtime archive contains a link or special file.");
                string path = PathFor(entry.Name, entry.Length);
                if (entry.EntryType == TarEntryType.Directory) Directory.CreateDirectory(path);
                else
                {
                    using (var output = new FileStream(path, FileMode.CreateNew)) entry.DataStream?.CopyTo(output);
                    if (OperatingSystem.IsLinux()) File.SetUnixFileMode(path, entry.Mode & (UnixFileMode)511);
                }
            }
        }
        if (!File.Exists(Path.Combine(destination, OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet"))
            || !Directory.Exists(Path.Combine(destination, "shared", "Microsoft.NETCore.App")))
            throw new SetupError("The runtime archive is incomplete.");
    }
}
