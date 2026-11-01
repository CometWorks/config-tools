using System.Diagnostics;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using CometWorks.ConfigTools;
using static Pulsar.Config.DesktopDialogs;

namespace Pulsar.Config;

internal sealed partial class ConfigWindow : Window
{
    private readonly Options options;
    private PluginEditor editor;
    private readonly ContentControl page = new();
    private readonly Grid shellBody = new();
    private readonly Dictionary<string, Button> navigationButtons = new();
    private readonly TextBlock location = Text("");
    private readonly TextBlock status = Text("Changes save automatically with .bak backups and take effect next launch.");
    private readonly StackPanel navigation = Stack();
    private readonly Button cancelOperation;
    private CancellationTokenSource? operation;
    private readonly CancellationTokenSource lifetime = new();
    private bool closeAfterOperation;
    internal ToolRelease? AvailableUpdate;
    internal bool Busy => operation is not null;
    internal Func<CancellationToken, Task<ToolRelease?>> CheckUpdate = SelfUpdate.Check;
    internal Func<ToolRelease, CancellationToken, Task> PrepareUpdate = SelfUpdate.Prepare;
    private static string AppearancePath => Path.Combine(Path.GetDirectoryName(ThemePreference.FilePath)!, "pulsar-desktop-theme");

    public ConfigWindow(Options options)
    {
        this.options = options;
        var catalog = InstallationDiscovery.Create();
        if (!options.TargetSpecified && options.Config is null)
            options.Target = catalog.SingleSavedInstallation()?.Path ?? options.Target;
        editor = new PluginEditor(options);
        Title = "PulsarConfig";
        Width = 1080; Height = 760; MinWidth = 760; MinHeight = 560;
        try { RequestedThemeVariant = System.IO.File.ReadAllText(AppearancePath).Trim() == "dark" ? ThemeVariant.Dark : ThemeVariant.Light; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { RequestedThemeVariant = ThemeVariant.Default; }
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(24, 20) };
        var brand = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, VerticalAlignment = VerticalAlignment.Center };
        brand.Children.Add(new Image { Width = 44, Height = 44, Source = new Avalonia.Media.Imaging.Bitmap(Avalonia.Platform.AssetLoader.Open(new Uri("avares://PulsarConfig/Assets/cometworks-mark.png"))) });
        location.Classes.Add("muted");
        brand.Children.Add(Stack(Heading("CometWorks / Pulsar", 22), location));
        header.Children.Add(brand);
        var appearance = Button("Light / dark", () => Safe(() =>
        {
            RequestedThemeVariant = ActualThemeVariant == ThemeVariant.Dark ? ThemeVariant.Light : ThemeVariant.Dark;
            Files.Write(AppearancePath, System.Text.Encoding.UTF8.GetBytes(RequestedThemeVariant == ThemeVariant.Dark ? "dark" : "light"));
        }));
        Grid.SetColumn(appearance, 1); header.Children.Add(appearance);
        foreach (var (name, action) in new (string, Action)[]
        {
            ("Home", Dashboard), ("Plugins", Plugins), ("Profiles", Profiles), ("Dev folders", DevFolders),
            ("Sources", Sources), ("Manage Pulsar", Setup), ("Tool updates", () => ToolUpdates()),
        })
        {
            var button = Button(name, () => { if (!Busy) Safe(action); });
            button.Classes.Add("nav"); button.HorizontalAlignment = HorizontalAlignment.Stretch;
            navigationButtons[name] = button; navigation.Children.Add(button);
        }
        navigation.Margin = new Thickness(16, 0, 16, 16);
        shellBody.ColumnDefinitions = new ColumnDefinitions("190,*");
        shellBody.Children.Add(navigation); Grid.SetColumn(page, 1); shellBody.Children.Add(page);
        page.Margin = new Thickness(8, 0, 24, 16);
        var layout = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto") };
        layout.Children.Add(header); Grid.SetRow(shellBody, 1); layout.Children.Add(shellBody);
        cancelOperation = Button("Cancel task", () => operation?.Cancel());
        cancelOperation.IsVisible = false;
        var footer = new DockPanel { Margin = new Thickness(24, 12) };
        DockPanel.SetDock(cancelOperation, Dock.Right); footer.Children.Add(cancelOperation); footer.Children.Add(status);
        Grid.SetRow(footer, 2); layout.Children.Add(footer);
        Content = layout;
        Closing += (_, e) =>
        {
            if (!Busy) return;
            e.Cancel = true; closeAfterOperation = true; operation?.Cancel();
            status.Text = "Cancelling; waiting for setup to finish safely…";
        };
        Closed += (_, _) => lifetime.Cancel();
        Opened += async (_, _) => await StartupUpdate();
        Dashboard();
    }

    private async void Safe(Action action) { try { action(); } catch (Exception error) { await Error(this, error); } }
    private async Task SafeAsync(Func<Task> action) { try { await action(); } catch (Exception error) { await Error(this, error); } }
    private void Show(string title, params Control[] controls)
    {
        navigation.IsVisible = true;
        page.Margin = new Thickness(8, 0, 24, 16);
        shellBody.ColumnDefinitions = new ColumnDefinitions("190,*"); Grid.SetColumn(page, 1);
        location.Text = $"{(editor.Game == "se2" ? "SPACE ENGINEERS 2" : "SPACE ENGINEERS 1")} · CONFIGURATION";
        foreach (var (name, button) in navigationButtons)
            button.Classes.Set("selected", name == title || (name == "Home" && title == "Your Pulsar installation")
                || (name == "Dev folders" && title == "Development folders") || (name == "Profiles" && title == "Plugin profiles") || (name == "Sources" && title == "Plugin sources"));
        var body = Stack(Heading(title, 30));
        foreach (var control in controls) body.Children.Add(control);
        page.Content = new ScrollViewer { Content = body, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
    }
    private TextBox ReadOnly(string value) => new() { Text = value, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, AcceptsReturn = true };

    internal void Dashboard()
    {
        bool installed = Installer.Modern(editor.Target);
        if (!installed) { StartWizard(); return; }
        var settings = SteamIntegration.Read(new Installer(options, _ => { }).Receipt);
        var start = AsyncButton("Start game", () => SafeAsync(StartGame)); start.IsEnabled = installed && !settings.Pending;
        var integration = settings.Mode == "compat-tool"
            ? Stack(Text("Steam compatibility tool"), Text(settings.Pending ? "Steam setup is pending. Apply it to select Pulsar for this game." : "Pulsar is selected in Steam for the configured game."),
                AsyncButton("Apply Steam setup…", ApplySteam))
            : Stack(Text("Steam launch options"), ReadOnly(editor.LaunchOptions), AsyncButton("Copy launch options", async () =>
                { if (Clipboard is { } clipboard) await clipboard.SetTextAsync(editor.LaunchOptions); }),
                Text("Paste into Steam → Game properties → General → Launch Options. Keep game arguments after %command%."),
                settings.Pending ? AsyncButton("Apply Steam cleanup…", ApplySteam) : Text(""));
        Show("Your Pulsar installation", Text(installed ? "Ready to configure and launch." : "Choose an installation, or install Pulsar to get started."),
            Actions(start, AsyncButton("Choose installation…", () => SafeAsync(OpenInstallation)), Button("Manage Pulsar", Setup)),
            Text("Installation"), ReadOnly(editor.Target), Text("Configuration"), ReadOnly(editor.ConfigDir), integration);
    }

    private async Task StartGame()
    {
        var command = editor.LaunchCommand();
        command.RedirectStandardOutput = true; command.RedirectStandardError = true;
        using var process = Process.Start(command) ?? throw new SetupError("Steam could not be started.");
        status.Text = "Launch requested through Steam.";
        var output = process.StandardOutput.ReadToEndAsync(); var error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync(lifetime.Token); await output;
        string message = await error;
        if (process.ExitCode != 0) throw new SetupError($"Steam exited with code {process.ExitCode}: {message.Trim()}");
    }

    private async Task OpenInstallation()
    {
        var catalog = InstallationDiscovery.Create();
        var known = new ComboBox { ItemsSource = catalog.Discover(options.Target).Select(i => i.Path).ToArray(), HorizontalAlignment = HorizontalAlignment.Stretch };
        var target = new TextBox { Text = options.Target };
        known.SelectionChanged += (_, _) => { if (known.SelectedItem is string value) target.Text = value; };
        var game = new ComboBox { ItemsSource = new[] { "Auto (saved game)", "Space Engineers 1", "Space Engineers 2" }, SelectedIndex = Array.IndexOf(new[] { "auto", "se1", "se2" }, options.Game) };
        var config = new TextBox { Text = options.Config, Watermark = "Default configuration beside Pulsar" };
        var body = Stack(Text("Known installations"), known, Text("Installation folder"), target, Text("Game"), game, Text("Configuration override (optional)"), config);
        var dialog = Dialog("Choose Pulsar installation", body);
        dialog.Height = 600;
        using var searchCancellation = new CancellationTokenSource();
        dialog.Closed += (_, _) => searchCancellation.Cancel();
        var searchStatus = Text("");
        body.Children.Add(Actions(AsyncButton("Browse…", async () =>
        { if (await Folder(dialog, "Choose Pulsar folder") is { } folder) target.Text = folder; }),
            AsyncButton("Search folder…", async () =>
            {
                if (await Folder(dialog, "Search for Pulsar installations") is not { } root) return;
                await SafeAsync(async () =>
                {
                    searchStatus.Text = "Searching…";
                    bool limited = false;
                    var found = await Task.Run(() => catalog.Search(root, searchCancellation.Token, out limited));
                    known.ItemsSource = found.Select(i => i.Path).ToArray();
                    searchStatus.Text = $"Found {found.Count} installation(s)." + (limited ? " Search limit reached; choose a narrower folder." : "");
                    if (found.Count > 0) known.SelectedIndex = 0;
                });
            })));
        body.Children.Add(searchStatus);
        body.Children.Add(Actions(Button("Cancel", () => dialog.Close()), AsyncButton("Open", async () =>
        {
            try
            {
                var candidate = new Options { Target = target.Text ?? "", Game = new[] { "auto", "se1", "se2" }[Math.Max(0, game.SelectedIndex)], Config = string.IsNullOrWhiteSpace(config.Text) ? null : config.Text };
                var next = new PluginEditor(candidate);
                options.Target = next.Target; options.TargetSpecified = true; options.Game = candidate.Game; options.Config = candidate.Config;
                options.Integration = "auto"; options.SteamRoot = null;
                editor = next; catalog.Remember(options.Target); dialog.Close();
                if (Installer.Modern(options.Target)) Dashboard(); else StartWizard();
            }
            catch (Exception error) { await Error(dialog, error); }
        })));
        await dialog.ShowDialog(this);
    }

    internal void Plugins()
    {
        var filter = new TextBox { Watermark = "Search plugins by name, ID or type" };
        var list = new ListBox { Height = 300 };
        Avalonia.Automation.AutomationProperties.SetName(filter, "Search plugins");
        Avalonia.Automation.AutomationProperties.SetName(list, "Available plugins");
        var detail = ReadOnly("Select a plugin to see its details.");
        List<PluginEntry> rows = [];
        void Refresh()
        {
            rows = editor.Plugins().Where(p => $"{p.Name} {p.Id} {p.Kind}".Contains(filter.Text ?? "", StringComparison.OrdinalIgnoreCase)).ToList();
            list.ItemsSource = rows.Select(p => $"{(p.Enabled ? "✓" : "○")}  {p.Name} · {p.Kind}").ToArray();
        }
        void Toggle() { if (list.SelectedIndex < 0) return; int index = list.SelectedIndex; editor.TogglePlugin(rows[index]); Refresh(); list.SelectedIndex = index; }
        filter.TextChanged += (_, _) => Safe(Refresh);
        list.SelectionChanged += (_, _) =>
        {
            if (list.SelectedIndex >= 0 && list.SelectedIndex < rows.Count)
            { var p = rows[list.SelectedIndex]; detail.Text = $"{p.Name}\n{p.Id} · {p.Kind}\n\n{p.Details}\n\nDependencies: {string.Join(", ", p.Dependencies)}"; }
        };
        list.DoubleTapped += (_, _) => Safe(Toggle);
        list.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Space) { e.Handled = true; Safe(Toggle); } };
        Refresh();
        Show("Plugins", Text("Enable or disable plugins in the active profile. Pulsar refreshes remote catalogs on launch."), filter, list,
            Actions(Button("Toggle selected", () => Safe(Toggle)), Button("Refresh", () => Safe(Refresh))), detail);
    }

    internal void Sources() => SourceScreen(false);
    internal void DevFolders() => SourceScreen(true);
    private void SourceScreen(bool devOnly)
    {
        var list = new ListBox { Height = 310 };
        Avalonia.Automation.AutomationProperties.SetName(list, devOnly ? "Development folders" : "Plugin sources");
        List<SourceEntry> rows = [];
        SourceEntry? Selected() => list.SelectedIndex >= 0 && list.SelectedIndex < rows.Count ? rows[list.SelectedIndex] : null;
        void Refresh()
        {
            rows = editor.SourcesList().Where(s => devOnly ? s.Kind == "LocalPlugin" : s.Kind != "LocalPlugin").ToList();
            list.ItemsSource = rows.Select(s => $"{(s.Enabled ? "✓" : "○")}  {s.Name} · {s.Kind} · {s.Key}"
                + (devOnly ? $" · {(editor.DevState(s.Id).Active ? "active" : "inactive")}" : "")).ToArray();
        }
        async Task Edit() { if (Selected() is { } source) { await EditSource(source.Kind, source); Refresh(); } }
        var kind = new ComboBox { ItemsSource = new[] { "Remote hub", "Plugin repository", "Local hub", "Workshop" }, SelectedIndex = 0 };
        Refresh();
        Show(devOnly ? "Development folders" : "Plugin sources", Text("Changes apply next launch. Removing a source keeps its files and saved profile selections."), list,
            devOnly ? Text("Choose a PluginData XML manifest to register a development folder.") : kind,
            Actions(AsyncButton("Add…", () => SafeAsync(async () =>
            { await EditSource(devOnly ? "LocalPlugin" : new[] { "RemoteHub", "RemotePlugin", "LocalHub", "Mod" }[kind.SelectedIndex], null); Refresh(); })),
                AsyncButton("Edit…", () => SafeAsync(Edit)),
                AsyncButton("Remove", () => SafeAsync(async () =>
                { if (Selected() is { } source && await Confirm(this, "Remove source", $"Unregister {source.Name}? Its files and profile selections are kept.")) { editor.RemoveSource(source); Refresh(); } })),
                Button("Refresh", () => Safe(Refresh))));
    }

    private async Task EditSource(string kind, SourceEntry? original)
    {
        var value = original is null ? new XElement(kind, new XElement("Enabled", true),
            kind is "RemoteHub" or "RemotePlugin" ? new XElement("Trusted", true) : null) : new XElement(original.Data);
        if (kind == "LocalPlugin" && original is null)
        {
            string? path = await File(this, "Select a plugin manifest");
            if (path is null) return;
            value.SetElementValue("Folder", Path.GetDirectoryName(path)); value.SetElementValue("File", Path.GetFileName(path));
            value.SetElementValue("Name", Path.GetFileName(Path.GetDirectoryName(path)));
        }
        var fields = new List<(string, string)> { ("Name", value.Element("Name")?.Value ?? "") };
        if (kind is "RemoteHub" or "RemotePlugin") { fields.Add(("Repo", value.Element("Repo")?.Value ?? "")); fields.Add(("Branch", value.Element("Branch")?.Value ?? "main")); }
        if (kind is "LocalHub" or "LocalPlugin") fields.Add(("Folder", value.Element("Folder")?.Value ?? ""));
        if (kind is "RemotePlugin" or "LocalPlugin") fields.Add(("File", value.Element("File")?.Value ?? ""));
        if (kind == "Mod") fields.Add(("ID", value.Element("ID")?.Value ?? ""));
        fields.Add(("Enabled", value.Element("Enabled")?.Value ?? "true"));
        if (kind is "RemoteHub" or "RemotePlugin") fields.Add(("Trusted", value.Element("Trusted")?.Value ?? "false"));
        if (kind == "LocalPlugin")
        { var state = original is null ? (Active: true, Debug: true) : editor.DevState(original.Id); fields.Add(("Active profile", state.Active.ToString().ToLowerInvariant())); fields.Add(("Debug build", state.Debug.ToString().ToLowerInvariant())); }
        var edited = await Form(this, original is null ? "Add " + kind : "Edit " + original.Name, fields);
        if (edited is null) return;
        foreach (var (name, text) in edited) if (name is not ("Active profile" or "Debug build")) value.SetElementValue(name, text.Trim());
        editor.PutSource(original, value, kind == "LocalPlugin" ? bool.Parse(edited["Active profile"]) : null, kind != "LocalPlugin" || bool.Parse(edited["Debug build"]));
    }

    internal void Profiles()
    {
        var list = new ListBox { Height = 320 };
        Avalonia.Automation.AutomationProperties.SetName(list, "Saved profiles");
        List<(string Key, string Name)> rows = [];
        string? Selected() => list.SelectedIndex >= 0 && list.SelectedIndex < rows.Count ? rows[list.SelectedIndex].Key : null;
        void Refresh() { rows = editor.Profiles().ToList(); list.ItemsSource = rows.Select(p => p.Name).ToArray(); }
        async Task Load()
        { if (Selected() is { } key && await Confirm(this, "Load profile", $"Replace the active plugin set with {key}?")) { editor.LoadProfile(key); status.Text = $"Loaded {key}. Applies next launch."; } }
        Refresh();
        Show("Plugin profiles", Text("Current.xml is the active plugin set. Save a named profile to reuse it later."), list,
            Actions(AsyncButton("Load", () => SafeAsync(Load)), AsyncButton("Save as…", () => SafeAsync(async () =>
            { var form = await Form(this, "Save active profile", [("Name", "")]); if (form is not null) { editor.SaveProfile(form["Name"]); Refresh(); } })),
                AsyncButton("Update", () => SafeAsync(async () =>
                { if (Selected() is { } key && await Confirm(this, "Update profile", $"Overwrite {key} with the active plugin set?")) { editor.UpdateProfile(key); Refresh(); } })),
                AsyncButton("Rename…", () => SafeAsync(async () =>
                { if (Selected() is not { } key) return; var form = await Form(this, "Rename profile", [("Name", key)]); if (form is not null) { editor.SaveProfile(form["Name"], key); Refresh(); } })),
                AsyncButton("Delete", () => SafeAsync(async () =>
                { if (Selected() is { } key && await Confirm(this, "Delete profile", $"Delete {key}? The active set is kept.")) { editor.DeleteProfile(key); Refresh(); } }))));
    }

    private async Task RunOperation(Func<CancellationToken, Task> action)
    {
        if (Busy) return;
        operation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        navigation.IsEnabled = false; page.IsEnabled = false; cancelOperation.IsVisible = true;
        try { await action(operation.Token); }
        catch (OperationCanceledException) { status.Text = "Operation cancelled; installation switch was not interrupted."; }
        catch (Exception error) { status.Text = error.Message; if (!closeAfterOperation) await Error(this, error); }
        finally
        {
            operation.Dispose(); operation = null; navigation.IsEnabled = true; page.IsEnabled = true; cancelOperation.IsVisible = false;
            if (closeAfterOperation) Close();
        }
    }

    internal void Setup()
    {
        var catalog = InstallationDiscovery.Create();
        var target = new TextBox { Text = options.Target };
        var game = new ComboBox { ItemsSource = new[] { "Auto (saved game)", "Space Engineers 1", "Space Engineers 2" }, SelectedIndex = Array.IndexOf(new[] { "auto", "se1", "se2" }, options.Game) };
        var version = new TextBox { Text = options.Version };
        var mode = new ComboBox { ItemsSource = new[] { "Launch argument option", "Install as Steam compatibility tool" }, SelectedIndex = SteamIntegration.Read(new Installer(options, _ => { }).Receipt).Mode == "compat-tool" ? 1 : 0 };
        if (options.Integration != "auto") mode.SelectedIndex = options.Integration == "compat-tool" ? 1 : 0;
        var steamRoot = new TextBox { Text = options.SteamRoot ?? SteamIntegration.Read(new Installer(options, _ => { }).Receipt).Root ?? Prerequisites.SteamRoots().FirstOrDefault(Directory.Exists), Watermark = "Steam client folder (contains config)" };
        foreach (var (control, name) in new (Control, string)[] { (target, "Installation folder"), (game, "Game"), (version, "Pulsar release"), (mode, "Installation method"), (steamRoot, "Steam client folder") })
            Avalonia.Automation.AutomationProperties.SetName(control, name);
        var installStatus = Text("");
        var log = new TextBox { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 120 };
        var fields = Stack(Text("Installation folder"), target, AsyncButton("Browse installation…", async () =>
            { if (await Folder(this, "Choose installation folder") is { } folder) target.Text = folder; }),
            Text("Game"), game, Text("Installation method"), mode,
            Text("Compatibility mode registers Pulsar in Steam and includes a private .NET runtime. Applying setup closes Steam, selects Pulsar for the chosen game, then restarts Steam. Native Steam only; Flatpak needs its own extension."),
            Text("Steam client folder"), steamRoot, AsyncButton("Browse Steam…", async () => { if (await Folder(this, "Choose Steam client folder") is { } folder) steamRoot.Text = folder; }),
            Text("Pulsar release"), version, Text(options.Archive is null ? "Use latest or a release tag." : $"Offline package: {options.Archive}"));
        Button? install = null, update = null, uninstall = null;
        void Refresh()
        {
            try { var item = catalog.Inspect(target.Text ?? ""); installStatus.Text = item.Status; if (install is not null) install.IsEnabled = item.CanInstall; if (update is not null) update.IsEnabled = item.CanUpdate; if (uninstall is not null) uninstall.IsEnabled = item.CanUninstall; }
            catch (Exception error) when (InstallationCatalog.IsPathError(error)) { installStatus.Text = error.Message; if (install is not null) install.IsEnabled = false; if (update is not null) update.IsEnabled = false; if (uninstall is not null) uninstall.IsEnabled = false; }
        }
        var actions = new WrapPanel();
        async Task Start(string action)
        {
            if (Busy) return;
            if (action != "check" && !await Confirm(this, "Confirm " + action,
                $"{action} Pulsar at {target.Text}?\n\nPrevious installations are backed up. Profiles and local plugins are kept."
                + (mode.SelectedIndex == 1 && action != "uninstall" ? "\n\nSteam setup will select Pulsar for this game after you accept the restart prompt." : ""))) return;
            options.Target = target.Text ?? ""; options.Game = new[] { "auto", "se1", "se2" }[game.SelectedIndex];
            options.Integration = mode.SelectedIndex == 1 ? "compat-tool" : "launch-options";
            options.SteamRoot = string.IsNullOrWhiteSpace(steamRoot.Text) ? null : steamRoot.Text;
            options.Version = version.Text?.Trim() ?? "latest";
            fields.IsEnabled = false; actions.IsEnabled = false;
            bool completed = false;
            await RunOperation(async token =>
            {
                void Report(string line) => Dispatcher.UIThread.Post(() => { log.Text = string.Join('\n', ((log.Text ?? "") + line + "\n").Split('\n').TakeLast(500)); log.CaretIndex = log.Text.Length; });
                var installer = new Installer(options, Report);
                await Task.Run(async () => { if (action == "check") Report(installer.CheckPrerequisites()); else await installer.Run(action, token); }, token);
                editor = new PluginEditor(options);
                if (action != "check") catalog.Remember(options.Target);
                status.Text = action == "check" ? "Prerequisite check complete." : "Pulsar " + action + " completed.";
                completed = true;
            });
            fields.IsEnabled = true; actions.IsEnabled = true; Refresh();
            if (completed && !closeAfterOperation && action != "check" && SteamIntegration.Read(new Installer(options, _ => { }).Receipt).Pending)
                await ApplySteam();
        }
        install = AsyncButton("Install", () => Start("install")); update = AsyncButton("Update", () => Start("update")); uninstall = AsyncButton("Uninstall", () => Start("uninstall"));
        foreach (var button in new[] { install, update, uninstall, AsyncButton("Check prerequisites", () => Start("check")) }) { button.Margin = new Thickness(0, 0, 8, 8); actions.Children.Add(button); }
        target.TextChanged += (_, _) => Refresh();
        mode.SelectionChanged += (_, _) => steamRoot.IsEnabled = mode.SelectedIndex == 1;
        steamRoot.IsEnabled = mode.SelectedIndex == 1;
        Refresh();
        Show("Manage Pulsar", fields, installStatus, actions, Text("Activity"), log);
    }

    private async Task ApplySteam()
    {
        if (Busy || !await Confirm(this, "Restart Steam to apply Pulsar", "Close games before continuing. PulsarConfig will ask Steam to exit, apply this installation's compatibility-tool settings, then reopen Steam if it was running.\n\nChoose Cancel to apply later from Home.", "Apply and restart Steam")) return;
        await RunOperation(async token =>
        {
            status.Text = "Waiting for Steam to close and applying setup…";
            await Task.Run(() => SteamIntegration.RestartAndApply(options, token), token);
            status.Text = "Steam setup applied. Pulsar is ready for the configured game.";
        });
    }

    internal async Task StartupUpdate()
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(8));
        try
        {
            var release = await CheckUpdate(timeout.Token);
            if (release is not null && !lifetime.IsCancellationRequested)
            { AvailableUpdate = release; status.Text = $"PulsarConfig {release.Version} is available. Open Tool updates to review it."; }
        }
        catch (Exception) { /* Offline startup remains usable. Manual update reports errors. */ }
    }

    internal void ToolUpdates(ToolRelease? release = null)
    {
        release ??= AvailableUpdate;
        var message = Text(release is null ? $"Installed: {SelfUpdate.VersionText}. Check for a newer stable release." : $"Installed: {SelfUpdate.VersionText}\nAvailable: {release.Version}");
        var update = AsyncButton("Update and close", async () =>
        {
            if (release is null || !await Confirm(this, "Update PulsarConfig", "The download is verified and the previous executable is kept as a backup. Close other PulsarConfig windows first. Reopen the tool after it closes.", "Update and close")) return;
            await RunOperation(async token => { await PrepareUpdate(release, token); closeAfterOperation = true; });
        });
        update.IsEnabled = release is not null;
        Show("Tool updates", message, Actions(AsyncButton("Check for updates", async () => await RunOperation(async token =>
        { release = await CheckUpdate(token); message.Text = release is null ? "PulsarConfig is up to date." : $"Available: {release.Version}"; update.IsEnabled = release is not null; })), update),
            Text("Tool updates are separate from Pulsar package updates. Your installation, plugins and profiles are kept."));
    }
}
