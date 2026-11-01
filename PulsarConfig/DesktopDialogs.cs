using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;

namespace Pulsar.Config;

internal static class DesktopDialogs
{
    internal static TextBlock Text(string text, double size = 14) => new()
    { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap };
    internal static TextBlock Heading(string text, double size = 30)
    { var heading = Text(text, size); heading.Classes.Add("heading"); return heading; }
    internal static TextBlock Muted(string text, double size = 14)
    { var value = Text(text, size); value.Classes.Add("muted"); return value; }
    internal static T Primary<T>(T button) where T : Button { button.Classes.Add("primary"); return button; }
    internal static Border Card(Control content) => new() { Classes = { "surface" }, Child = content };
    internal static StackPanel Stack(params Control[] controls)
    {
        var panel = new StackPanel { Spacing = 12 };
        foreach (var control in controls) panel.Children.Add(control);
        return panel;
    }
    internal static Button Button(string text, Action action)
    {
        var button = new Button { Content = text, Padding = new Thickness(16, 9) };
        button.Click += (_, _) => action();
        return button;
    }
    internal static Button AsyncButton(string text, Func<Task> action)
    {
        var button = new Button { Content = text, Padding = new Thickness(16, 9) };
        button.Click += async (_, _) =>
        {
            try { await action(); }
            catch (OperationCanceledException) { }
            catch (Exception error) { if (TopLevel.GetTopLevel(button) is Window owner) await Error(owner, error); }
        };
        return button;
    }
    internal static WrapPanel Actions(params Control[] buttons)
    {
        var panel = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var button in buttons) { button.Margin = new Thickness(0, 0, 8, 8); panel.Children.Add(button); }
        return panel;
    }
    internal static Window Dialog(string title, Control body) => new()
    {
        Title = title,
        Width = 650,
        Height = 460,
        MinWidth = 420,
        MinHeight = 260,
        WindowStartupLocation = WindowStartupLocation.CenterOwner,
        Content = new ScrollViewer { Content = body, Margin = new Thickness(24) },
    };
    internal static async Task<bool> Confirm(Window owner, string title, string message, string accept = "Continue")
    {
        var body = Stack(Text(message));
        var dialog = Dialog(title, body);
        dialog.Height = 300;
        body.Children.Add(Actions(Button("Cancel", () => dialog.Close(false)), Button(accept, () => dialog.Close(true))));
        return await dialog.ShowDialog<bool>(owner);
    }
    internal static async Task Error(Window owner, Exception error)
    {
        var body = Stack(Text(error.Message));
        var dialog = Dialog("PulsarConfig", body);
        dialog.Height = 280;
        body.Children.Add(Button("Close", () => dialog.Close()));
        await dialog.ShowDialog(owner);
    }
    internal static async Task<Dictionary<string, string>?> Form(Window owner, string title, IEnumerable<(string Name, string Value)> fields)
    {
        var body = Stack();
        var inputs = new Dictionary<string, Control>();
        foreach (var (name, value) in fields)
        {
            Control input = name is "Enabled" or "Trusted" or "Active profile" or "Debug build"
                ? new CheckBox { Content = name, IsChecked = value is "true" or "1" }
                : new TextBox { Text = value, Watermark = name };
            Avalonia.Automation.AutomationProperties.SetName(input, name);
            inputs[name] = input;
            if (input is not CheckBox) body.Children.Add(Text(name));
            body.Children.Add(input);
        }
        var dialog = Dialog(title, body);
        body.Children.Add(Actions(Button("Cancel", () => dialog.Close()), Button("Save", () => dialog.Close(
            inputs.ToDictionary(pair => pair.Key, pair => pair.Value is CheckBox flag
                ? (flag.IsChecked == true).ToString().ToLowerInvariant() : ((TextBox)pair.Value).Text ?? "")))));
        return await dialog.ShowDialog<Dictionary<string, string>?>(owner);
    }
    internal static async Task<string?> Folder(Window owner, string title)
    {
        var selected = await owner.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title, AllowMultiple = false });
        return selected.FirstOrDefault()?.TryGetLocalPath();
    }
    internal static async Task<string?> File(Window owner, string title)
    {
        var selected = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        { Title = title, AllowMultiple = false, FileTypeFilter = [new FilePickerFileType("Plugin manifest") { Patterns = ["*.xml"] }] });
        return selected.FirstOrDefault()?.TryGetLocalPath();
    }
}
