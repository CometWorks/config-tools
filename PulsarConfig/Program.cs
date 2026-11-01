using Avalonia;
using System.Runtime.InteropServices;

namespace Pulsar.Config;

internal sealed class Options
{
    public string? Action,
        Config,
        Archive,
        Sha256,
        SteamRoot;
    public string Integration = "auto";
    public string Target =
        Environment.GetEnvironmentVariable("PULSAR_DATA_DIR")
        ?? (
            Installer.Modern(AppContext.BaseDirectory)
                ? AppContext.BaseDirectory
                : Path.Combine(Files.DataHome, "Pulsar")
        );
    public string Version = "latest",
        Game = "auto";
    public bool TargetSpecified = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PULSAR_DATA_DIR"));
    public bool Yes,
        Help;

    public static Options Parse(string[] args)
    {
        args = args.SelectMany(arg =>
                arg.StartsWith("--", StringComparison.Ordinal) && arg.Contains('=')
                    ? arg.Split('=', 2)
                    : new[] { arg }
            )
            .ToArray();
        var options = new Options();
        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];
            string Value() =>
                ++i < args.Length ? args[i] : throw new SetupError($"Missing value for {arg}.");
            switch (arg)
            {
                case "install"
                or "update"
                or "uninstall"
                or "check"
                or "apply-steam" when options.Action is null:
                    options.Action = arg;
                    break;
                case "--target":
                    options.Target = Value();
                    options.TargetSpecified = true;
                    break;
                case "--config":
                    options.Config = Value();
                    break;
                case "--archive":
                    options.Archive = Value();
                    break;
                case "--sha256":
                    options.Sha256 = Value();
                    break;
                case "--version":
                    options.Version = Value();
                    break;
                case "--game":
                    options.Game = Value();
                    break;
                case "--integration":
                    options.Integration = Value();
                    break;
                case "--steam-root":
                    options.SteamRoot = Value();
                    break;
                case "--yes":
                    options.Yes = true;
                    break;
                case "--help" or "-h":
                    options.Help = true;
                    break;
                default:
                    throw new SetupError($"Unknown argument: {arg}");
            }
        }
        if (options.Game is not ("auto" or "se1" or "se2"))
            throw new SetupError("Choose --game auto, se1 or se2.");
        if (options.Integration is not ("auto" or "launch-options" or "compat-tool"))
            throw new SetupError("Choose --integration auto, launch-options or compat-tool.");
        return options;
    }
}

internal static class Program
{
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AttachConsole(uint processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "MessageBoxW")]
    private static extern int MessageBox(IntPtr owner, string text, string caption, uint type);

    [DllImport("libc")]
    private static extern uint geteuid();

    [STAThread]
    private static int Main(string[] args)
    {
        if (OperatingSystem.IsWindows() && args.Length > 0) AttachConsole(unchecked((uint)-1));
        bool desktopRequested = args.Length == 0;
        try
        {
            if (CometWorks.ConfigTools.SelfUpdate.Handle(args).GetAwaiter().GetResult() is int updateResult)
                return updateResult;
            var options = Options.Parse(args);
            desktopRequested = options.Action is null && !options.Help;
            if (options.Help)
            {
                Console.WriteLine(
                    """
                    Pulsar configuration — omit the action to open the desktop app.
                    PulsarConfig [install|update|uninstall|check|apply-steam] [options]

                    --target DIR     Installation folder
                    --game GAME      auto (saved choice), se1 or se2
                    --config DIR     Active configuration (default: TARGET/Legacy or Modern)
                    --version TAG    Pulsar release tag, or latest
                    --archive FILE   Use a local release .zip or .tar.gz
                    --sha256 HEX     Expected checksum for a local archive
                    --integration MODE  auto (saved), launch-options or compat-tool
                    --steam-root DIR Steam client folder for compatibility-tool registration
                    --yes            Confirm an explicitly named CLI action
                    --check-update   Check for a newer PulsarConfig release
                    --self-update    Update this tool executable (separate from Pulsar)
                    --tool-version   Print the installed tool version
                    --help           Show this help
                    """
                );
                return 0;
            }
            if (!(OperatingSystem.IsLinux() || OperatingSystem.IsWindows()) || RuntimeInformation.OSArchitecture != Architecture.X64)
                throw new SetupError("Pulsar supports Linux x64 and Windows x64.");
            if (OperatingSystem.IsLinux() && geteuid() == 0)
                throw new SetupError("Run as your normal Steam user, without sudo.");
            if (options.Action == "check")
            {
                Console.WriteLine(new Installer(options, Console.WriteLine).CheckPrerequisites());
                return 0;
            }
            if (options.Action is null)
            {
                DesktopApp.Options = options;
                DesktopApp.Build().StartWithClassicDesktopLifetime(args);
            }
            else
            {
                if (!options.Yes)
                    throw new SetupError(
                        "Use --yes to confirm a CLI action, or omit the action for the desktop app."
                    );
                using var cancellation = new CancellationTokenSource();
                Console.CancelKeyPress += (_, e) =>
                {
                    e.Cancel = true;
                    cancellation.Cancel();
                };
                if (options.Action == "apply-steam")
                    SteamIntegration.Apply(options); // CLI never closes or restarts Steam without a desktop prompt.
                else new Installer(options, Console.WriteLine).Run(
                    options.Action,
                    cancellation.Token
                ).GetAwaiter().GetResult();
            }
            return 0;
        }
        catch (OperationCanceledException)
        {
            Console.Error.WriteLine("Setup cancelled.");
            return 130;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine($"Pulsar setup: {error.Message}");
            if (OperatingSystem.IsWindows() && desktopRequested)
                MessageBox(IntPtr.Zero, error.Message, "PulsarConfig", 0x10);
            return 1;
        }
    }
}

internal sealed class SetupError(string message) : Exception(message);
