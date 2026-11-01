using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CometWorks.ConfigTools;
using Pulsar.Config;
using Xunit;

[assembly: AvaloniaTestApplication(typeof(PulsarConfigTests.TestApp))]
namespace PulsarConfigTests;

public static class TestApp
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<DesktopApp>()
        .UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

public sealed class DesktopTests : IDisposable
{
    private readonly PluginEditorTests fixture = new();
    public void Dispose() => fixture.Dispose();

    [AvaloniaFact]
    public void All_desktop_screens_render_without_creating_configuration()
    {
        var window = new ConfigWindow(fixture.Options) { CheckUpdate = _ => Task.FromResult<ToolRelease?>(null) };
        window.Show();
        try
        {
            foreach (Action navigate in new Action[] { window.Plugins, window.DevFolders, window.Sources, window.Profiles, window.Setup, () => window.ToolUpdates(), window.Dashboard })
            {
                navigate(); window.UpdateLayout();
                Assert.NotEmpty(window.GetVisualDescendants().OfType<Button>());
            }
            Assert.False(File.Exists(fixture.Editor.CurrentPath));
            Assert.False(File.Exists(fixture.Editor.SourcesPath));
            Assert.DoesNotContain(AppDomain.CurrentDomain.GetAssemblies(), a => a.GetName().Name == "Terminal.Gui");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Setup_offers_both_installation_methods_and_only_valid_actions()
    {
        var window = new ConfigWindow(fixture.Options) { CheckUpdate = _ => Task.FromResult<ToolRelease?>(null) };
        window.Show();
        try
        {
            window.Setup(); window.UpdateLayout();
            var choices = window.GetVisualDescendants().OfType<ComboBox>().SelectMany(c => c.Items.Cast<object>()).ToArray();
            Assert.Contains("Launch argument option", choices);
            Assert.Contains("Install as Steam compatibility tool", choices);
            var buttons = window.GetVisualDescendants().OfType<Button>().ToArray();
            Assert.False(buttons.Single(b => Equals(b.Content, "Install")).IsEnabled);
            Assert.True(buttons.Single(b => Equals(b.Content, "Update")).IsEnabled);
            Assert.True(buttons.Single(b => Equals(b.Content, "Uninstall")).IsEnabled);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void First_time_wizard_guides_choices_and_keeps_them_when_going_back()
    {
        var options = new Options { Target = fixture.Options.Target + "-new", TargetSpecified = true };
        var window = new ConfigWindow(options) { CheckUpdate = _ => Task.FromResult<ToolRelease?>(null) };
        window.Show();
        try
        {
            Assert.Equal(0, window.WizardStep);
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == "Your game. Your plugins.");
            window.WizardNext(); window.UpdateLayout();
            Assert.Equal(1, window.WizardStep);
            window.GetVisualDescendants().OfType<RadioButton>().Single(r => Avalonia.Automation.AutomationProperties.GetName(r) == "Space Engineers 2").IsChecked = true;
            window.WizardNext(); window.UpdateLayout();
            Assert.Equal(2, window.WizardStep);
            window.GetVisualDescendants().OfType<RadioButton>().Single(r => Avalonia.Automation.AutomationProperties.GetName(r) == "Launch argument option").IsChecked = true;
            window.WizardNext(); window.UpdateLayout();
            Assert.Equal(3, window.WizardStep);
            var target = window.GetVisualDescendants().OfType<TextBox>().Single(t => Avalonia.Automation.AutomationProperties.GetName(t) == "Pulsar installation folder");
            target.Text = options.Target + " with spaces";
            window.WizardNext(); window.UpdateLayout();
            Assert.Equal(4, window.WizardStep);
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == "Space Engineers 2");
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == options.Target + " with spaces");
            window.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, "← Back"))
                .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            window.UpdateLayout();
            Assert.Equal(3, window.WizardStep);
            Assert.Equal(options.Target + " with spaces", window.GetVisualDescendants().OfType<TextBox>()
                .Single(t => Avalonia.Automation.AutomationProperties.GetName(t) == "Pulsar installation folder").Text);
            Assert.False(Directory.Exists(options.Target));
            Assert.False(File.Exists(fixture.Editor.CurrentPath));
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(800, false)]
    [InlineData(1200, false)]
    [InlineData(800, true)]
    [InlineData(1200, true)]
    public void Wizard_choices_fill_window_and_selected_hover_keeps_its_colour(int width, bool dark)
    {
        var window = new ConfigWindow(new Options { Target = fixture.Options.Target + "-new", TargetSpecified = true })
        { Width = width, RequestedThemeVariant = dark ? Avalonia.Styling.ThemeVariant.Dark : Avalonia.Styling.ThemeVariant.Light,
            CheckUpdate = _ => Task.FromResult<ToolRelease?>(null) };
        window.Show();
        try
        {
            window.WizardNext(); window.UpdateLayout();
            var choice = window.GetVisualDescendants().OfType<RadioButton>().Single(r => r.IsChecked == true);
            var frame = choice.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "ChoiceFrame");
            var dot = choice.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "ChoiceDot");
            Assert.True(choice.Bounds.Width > width - 110, $"Choice width {choice.Bounds.Width} does not fill window {width}.");
            var indicator = (Border)dot.Parent!;
            var point = indicator.TranslatePoint(new Point(0, indicator.Bounds.Height / 2), choice)!.Value;
            Assert.InRange(point.Y, choice.Bounds.Height / 2 - 1, choice.Bounds.Height / 2 + 1);
            var colour = ((Avalonia.Media.ISolidColorBrush)frame.Background!).Color;
            var hover = choice.TranslatePoint(new Point(choice.Bounds.Width / 2, choice.Bounds.Height / 2), window)!.Value;
            window.MouseMove(hover);
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(2);
            Assert.True(choice.IsPointerOver);
            Assert.Equal(colour, ((Avalonia.Media.ISolidColorBrush)frame.Background!).Color);
            if (width == 1200 && Environment.GetEnvironmentVariable("PULSAR_UI_CAPTURE") is { } directory)
            {
                Directory.CreateDirectory(directory);
                using (var image = window.CaptureRenderedFrame()) { Assert.NotNull(image); image.Save(Path.Combine(directory, dark ? "game-dark.png" : "game.png")); }
                window.WizardNext(); window.UpdateLayout();
                window.GetVisualDescendants().OfType<RadioButton>().First().IsChecked = true;
                AvaloniaHeadlessPlatform.ForceRenderTimerTick(2);
                using (var image = window.CaptureRenderedFrame()) { Assert.NotNull(image); image.Save(Path.Combine(directory, dark ? "steam-method-dark.png" : "steam-method.png")); }
            }
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task Startup_update_never_installs_or_interrupts_the_current_screen(bool newer, bool offline)
    {
        bool prepared = false;
        var release = new ToolRelease("pulsarconfig-v9.0.0", new Version(9, 0, 0), "fixture", "fixture");
        var window = new ConfigWindow(fixture.Options)
        {
            CheckUpdate = _ => offline ? Task.FromException<ToolRelease?>(new IOException("Offline")) : Task.FromResult(newer ? release : null),
            PrepareUpdate = (_, _) => { prepared = true; return Task.CompletedTask; },
        };
        window.Show();
        try
        {
            window.Profiles();
            await window.StartupUpdate();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(newer && !offline ? release : null, window.AvailableUpdate);
            Assert.False(prepared);
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Plugin profiles");
        }
        finally { window.Close(); }
    }
}
