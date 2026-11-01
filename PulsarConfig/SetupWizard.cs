using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Threading;
using CometWorks.ConfigTools;
using static Pulsar.Config.DesktopDialogs;

namespace Pulsar.Config;

internal sealed partial class ConfigWindow
{
    private Options? wizardOptions;
    internal int WizardStep { get; private set; }
    private string wizardLog = "";
    private bool wizardInstalled;

    internal void StartWizard()
    {
        wizardOptions = new Options
        {
            Target = options.Target, Game = options.Game == "auto" ? "se1" : options.Game,
            Integration = options.Integration == "auto" ? "launch-options" : options.Integration,
            SteamRoot = options.SteamRoot ?? Prerequisites.SteamRoots().FirstOrDefault(root => Directory.Exists(Path.Combine(root, "config")) && !root.Contains("/.var/app/", StringComparison.Ordinal)),
            Version = options.Version, Config = options.Config, Archive = options.Archive, Sha256 = options.Sha256,
        };
        WizardStep = 0; wizardLog = ""; wizardInstalled = false;
        RenderWizard();
    }

    private static RadioButton Choice(string group, string title, string description, bool selected, Action select)
    {
        var choice = new RadioButton
        {
            GroupName = group, IsChecked = selected, Classes = { "choice" },
            Content = Stack(Heading(title, 18), Muted(description)),
        };
        Avalonia.Automation.AutomationProperties.SetName(choice, title);
        choice.PropertyChanged += (_, args) => { if (args.Property == ToggleButton.IsCheckedProperty && choice.IsChecked == true) select(); };
        return choice;
    }

    private void RenderWizard()
    {
        var draft = wizardOptions!;
        navigation.IsVisible = false;
        shellBody.ColumnDefinitions = new ColumnDefinitions("*"); Grid.SetColumn(page, 0);
        page.Margin = new Thickness(36, 12, 36, 24);
        location.Text = "SET UP YOUR GAME. MAKE IT YOURS.";
        status.Text = "Pulsar setup · Your game files and saves stay in place.";
        var content = Stack(); content.HorizontalAlignment = HorizontalAlignment.Stretch;
        if (WizardStep == 0)
        {
            var eyebrow = Text("WELCOME TO PULSAR"); eyebrow.Classes.Add("eyebrow");
            var title = Heading("Your game. Your plugins.", 42);
            title.Margin = new Thickness(0, 8, 0, 4);
            content.Children.Add(eyebrow); content.Children.Add(title);
            content.Children.Add(Muted("Set up Pulsar for Space Engineers, connect it to Steam, and choose the plugins you want to play with.", 17));
            var path = Stack(Heading("A few steps, then you're ready.", 21),
                Muted("01   Choose Space Engineers 1 or 2"), Muted("02   Choose how Steam launches Pulsar"),
                Muted("03   Install and finish your Steam setup"));
            content.Children.Add(Card(path));
            content.Children.Add(Actions(Primary(Button("Set up Pulsar →", WizardNext)),
                AsyncButton("I already have Pulsar…", () => SafeAsync(OpenInstallation))));
            content.Children.Add(Muted("Pulsar and the config tool are free. Steam and a copy of the selected game are required.", 12));
            if (SteamIntegration.Read(new Installer(options, _ => { }).Receipt).Pending)
                content.Children.Add(Card(Stack(Heading("Finish your previous Steam setup", 20), Muted("A Steam setting change is still pending from your previous installation."),
                    AsyncButton("Apply Steam cleanup…", async () => { await ApplySteam(); RenderWizard(); }))));
        }
        else
        {
            var progress = new WrapPanel { Margin = new Thickness(0, 0, 0, 16) };
            string[] stages = ["Game", "Steam", "Location", "Install", "Finish"];
            for (int i = 0; i < stages.Length; i++)
            {
                var step = Text($"{(i + 1 < WizardStep ? "✓" : (i + 1).ToString("00"))}  {stages[i]}", 12);
                step.Margin = new Thickness(0, 0, 28, 12);
                step.Classes.Add(i + 1 == WizardStep ? "eyebrow" : "muted"); progress.Children.Add(step);
            }
            content.Children.Add(progress);
            switch (WizardStep)
            {
                case 1:
                    content.Children.Add(Heading("Which game are we setting up?", 34));
                    content.Children.Add(Muted("The same Pulsar installation can support both. Choose the game you want to set up first."));
                    content.Children.Add(Choice("game", "Space Engineers 1", "The original Space Engineers. Launches with Pulsar's Interim loader.", draft.Game == "se1", () => draft.Game = "se1"));
                    content.Children.Add(Choice("game", "Space Engineers 2", "The next generation of Space Engineers. Launches with Pulsar's Modern loader.", draft.Game == "se2", () => draft.Game = "se2"));
                    break;
                case 2:
                    content.Children.Add(Heading("How should Steam launch Pulsar?", 34));
                    content.Children.Add(Muted("Both options start your game through Steam and keep its overlay and controller settings."));
                    content.Children.Add(Choice("method", "Install as Steam compatibility tool", "Let PulsarConfig connect Pulsar to this game in Steam. Includes a private .NET runtime. You'll be prompted to restart Steam after installation.", draft.Integration == "compat-tool", () => draft.Integration = "compat-tool"));
                    content.Children.Add(Choice("method", "Launch argument option", "Install Pulsar, then copy a command into the game's Steam Launch Options. Requires an installed .NET 10 runtime for Pulsar.", draft.Integration == "launch-options", () => draft.Integration = "launch-options"));
                    if (OperatingSystem.IsWindows()) content.Children.Add(Muted("Custom compatibility tools on Windows still need live Steam validation. Launch arguments are the established Windows option.", 12));
                    else content.Children.Add(Muted("Compatibility mode requires native Steam. Flatpak Steam needs a separate sandbox-compatible extension.", 12));
                    break;
                case 3:
                    content.Children.Add(Heading("Give Pulsar a home.", 34));
                    content.Children.Add(Muted("Use a separate Pulsar folder. Your Space Engineers installation and saves stay where they are."));
                    var target = new TextBox { Text = draft.Target };
                    Avalonia.Automation.AutomationProperties.SetName(target, "Pulsar installation folder");
                    target.PropertyChanged += (_, args) => { if (args.Property == TextBox.TextProperty) draft.Target = target.Text ?? ""; };
                    content.Children.Add(Card(Stack(Text("Pulsar installation folder"), target,
                        AsyncButton("Choose folder…", async () => { if (await Folder(this, "Choose a dedicated Pulsar folder") is { } folder) target.Text = folder; }))));
                    if (draft.Integration == "compat-tool")
                    {
                        var steam = new TextBox { Text = draft.SteamRoot, Watermark = "Steam client folder (contains config)" };
                        Avalonia.Automation.AutomationProperties.SetName(steam, "Steam client folder");
                        steam.PropertyChanged += (_, args) => { if (args.Property == TextBox.TextProperty) draft.SteamRoot = steam.Text; };
                        content.Children.Add(Card(Stack(Text("Steam client folder"), steam, Muted("Detected automatically when possible. Choose the Steam client folder, not a game library."),
                            AsyncButton("Choose Steam folder…", async () => { if (await Folder(this, "Choose Steam client folder") is { } folder) steam.Text = folder; }))));
                    }
                    var release = new TextBox { Text = draft.Version };
                    release.PropertyChanged += (_, args) => { if (args.Property == TextBox.TextProperty) draft.Version = release.Text?.Trim() ?? "latest"; };
                    Avalonia.Automation.AutomationProperties.SetName(release, "Pulsar release");
                    content.Children.Add(new Expander { Header = "Advanced options", HorizontalAlignment = HorizontalAlignment.Stretch,
                        Content = Stack(Text("Pulsar release"), release, Muted(draft.Archive is null ? "Use latest for the current stable release, or enter a specific release tag." : "Local archive: " + draft.Archive)) });
                    break;
                case 4:
                    content.Children.Add(Heading("Ready to install Pulsar.", 34));
                    content.Children.Add(Muted("Review your setup. Installation starts when you choose Install Pulsar."));
                    content.Children.Add(Card(Stack(Summary("GAME", draft.Game == "se2" ? "Space Engineers 2" : "Space Engineers 1"),
                        Summary("STEAM SETUP", draft.Integration == "compat-tool" ? "Steam compatibility tool · runtime included" : "Launch arguments · copy command after installing"),
                        Summary("INSTALLATION", draft.Target), Summary("RELEASE", draft.Archive ?? draft.Version))));
                    content.Children.Add(Muted("Close Pulsar and the game before continuing. Existing settings are kept. Steam will only restart after you accept its setup prompt.", 12));
                    if (wizardLog.Length > 0) content.Children.Add(Log());
                    break;
                case 5:
                    content.Children.Add(Heading("Pulsar is installed.", 34));
                    var settings = SteamIntegration.Read(new Installer(options, _ => { }).Receipt);
                    if (draft.Integration == "compat-tool")
                    {
                        content.Children.Add(Muted(settings.Pending ? "One more step: connect Pulsar to your game in Steam." : "Your Steam setup is complete. You're ready to choose plugins and play.", 17));
                        if (settings.Pending) content.Children.Add(Card(Stack(Heading("Finish your Steam setup", 21),
                            Muted("Close any games, then apply setup. We'll ask Steam to exit, select Pulsar for this game, and reopen Steam if it was running."),
                            Primary(AsyncButton("Apply and restart Steam…", async () => { await ApplySteam(); RenderWizard(); })))));
                    }
                    else
                    {
                        content.Children.Add(Muted("Copy this command into Steam → Game properties → General → Launch Options.", 17));
                        content.Children.Add(Card(Stack(ReadOnly(editor.LaunchOptions), Primary(AsyncButton("Copy launch options", async () =>
                            { if (Clipboard is { } clipboard) await clipboard.SetTextAsync(editor.LaunchOptions); })),
                            Muted("Keep any extra game arguments after %command%. Pulsar requires the .NET 10 runtime."))));
                    }
                    var start = AsyncButton("Start game", () => SafeAsync(StartGame)); start.IsEnabled = !settings.Pending;
                    content.Children.Add(Actions(Primary(Button("Open Pulsar dashboard →", Dashboard)), start));
                    break;
            }
            if (WizardStep < 5)
                content.Children.Add(Actions(Button("← Back", () => { if (!Busy) { WizardStep--; RenderWizard(); } }),
                    WizardStep == 4 ? Primary(AsyncButton(wizardInstalled ? "Continue" : "Install Pulsar", InstallFromWizard)) : Primary(Button("Continue →", WizardNext))));
        }
        page.Content = new ScrollViewer { Content = content, HorizontalContentAlignment = HorizontalAlignment.Stretch, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    }

    private static Control Summary(string label, string value)
    {
        var name = Text(label, 10); name.Classes.Add("eyebrow");
        return Stack(name, Text(value));
    }
    private TextBox Log() => new() { Text = wizardLog, IsReadOnly = true, AcceptsReturn = true, TextWrapping = Avalonia.Media.TextWrapping.Wrap, Height = 145 };

    internal void WizardNext() => Safe(() =>
    {
        if (Busy) return;
        if (WizardStep == 3)
        {
            var draft = wizardOptions!;
            draft.Target = Files.InstallPath(draft.Target);
            var catalog = InstallationDiscovery.Create();
            if (!catalog.Inspect(draft.Target).CanInstall)
                throw new SetupError("This folder already contains an installation or other files. Open it from 'I already have Pulsar', or choose an empty Pulsar folder.");
            _ = SteamIntegration.Resolve(draft, new Installer(draft, _ => { }).Receipt);
        }
        WizardStep++; RenderWizard();
    });

    private async Task InstallFromWizard()
    {
        if (Busy) return;
        var draft = wizardOptions!;
        var log = Log();
        var panel = Stack(Heading("Installing Pulsar…", 34), Muted("Downloading, verifying and preparing your installation. You can cancel before the files are switched."),
            new ProgressBar { IsIndeterminate = true }, log);
        page.Content = panel;
        await RunOperation(async token =>
        {
            void Report(string line) => Dispatcher.UIThread.Post(() => { wizardLog = string.Join('\n', (wizardLog + line + "\n").Split('\n').TakeLast(500)); log.Text = wizardLog; log.CaretIndex = log.Text.Length; });
            await Task.Run(() => new Installer(draft, Report).Run("install", token), token);
            options.Target = draft.Target; options.TargetSpecified = true; options.Game = draft.Game;
            options.Integration = draft.Integration; options.SteamRoot = draft.SteamRoot;
            options.Version = draft.Version; options.Config = draft.Config;
            editor = new PluginEditor(options); wizardInstalled = true;
            InstallationDiscovery.Create().Remember(options.Target);
        });
        if (closeAfterOperation) return;
        WizardStep = wizardInstalled ? 5 : 4;
        RenderWizard();
        if (wizardInstalled && SteamIntegration.Read(new Installer(options, _ => { }).Receipt).Pending)
        { await ApplySteam(); RenderWizard(); }
    }
}
