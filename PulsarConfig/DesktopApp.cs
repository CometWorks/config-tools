using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Themes.Fluent;

namespace Pulsar.Config;

internal sealed class DesktopApp : Application
{
    internal static Options Options = new();
    internal static AppBuilder Build() => AppBuilder.Configure<DesktopApp>().UsePlatformDetect();
    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        Styles.Add(new StyleInclude(new Uri("avares://PulsarConfig/")) { Source = new Uri("avares://PulsarConfig/DesktopStyles.axaml") });
    }
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = new ConfigWindow(Options);
        base.OnFrameworkInitializationCompleted();
    }
}
