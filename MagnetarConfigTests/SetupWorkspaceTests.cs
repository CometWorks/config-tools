using System;
using System.IO;
using System.Linq;
using System.Reflection;
using CometWorks.ConfigTools;
using Terminal.Gui;
using Xunit;
namespace Magnetar.Config.Tests;
[Collection("ui-single-threaded")]
public sealed class SetupWorkspaceTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "setup-ui-" + Guid.NewGuid().ToString("N"));
    private InstallationCatalog Catalog() => new("Test", Path.Combine(root, "receipts"),
        path => new(path, File.Exists(Path.Combine(path, "launcher")) ? InstallationKind.Current : InstallationKind.Unknown), [], Path.Combine(root, "history.json"));
    private string Install(string name) { string path = Path.Combine(root, name); Directory.CreateDirectory(path); File.WriteAllText(Path.Combine(path, "launcher"), "fixture"); return path; }
    public void Dispose() { if (Directory.Exists(root)) Directory.Delete(root, true); }
    [Theory]
    [InlineData(80, 24, false)]
    [InlineData(132, 40, false)]
    [InlineData(80, 24, true)]
    public void Setup_actions_fit_and_focused_fields_scroll_into_view(int width, int height, bool turbo)
    {
        var driver = new FakeDriver();
        var loop = (IMainLoopDriver)Activator.CreateInstance(typeof(FakeDriver).Assembly.GetType("Terminal.Gui.FakeMainLoop")!,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new object[] { driver }, null)!;
        Application.Init(driver, loop);
        try
        {
            driver.SetBufferSize(width, height);
            TerminalTheme.Apply(turbo ? ThemeKind.Turbo : ThemeKind.Sandstone);
            using var pointer = new PointerHighlight();
            using var screen = new SetupWorkspace(Catalog(), Install("ui"), 14);
            var release = screen.Field(6, "Release", "latest");
            var last = screen.Field(12, "DS binaries", "some folder");
            var state = Application.Begin(screen.Dialog);
            try
            {
                screen.Dialog.LayoutSubviews();
                Assert.False(screen.Actions["install"].Enabled);
                Assert.True(screen.Actions["update"].Enabled);
                Assert.True(screen.Actions["uninstall"].Enabled);
                foreach (var button in screen.Actions.Values.Append(screen.Cancel).Append(screen.Back))
                {
                    Assert.Equal(3, button.Frame.Height);
                    Assert.True(button.Frame.X >= 0 && button.Frame.Right <= screen.Dialog.Bounds.Width);
                    Assert.True(button.Frame.Y >= screen.Fields.Frame.Bottom);
                    Assert.True(button.Frame.Bottom <= screen.Dialog.Bounds.Height);
                }
                last.SetFocus();
                int visibleTop = -screen.Fields.ContentOffset.Y;
                Assert.InRange(last.Frame.Y, visibleTop, visibleTop + screen.Fields.Bounds.Height - 1);
                screen.Target.SetFocus();
                Assert.Equal(0, screen.Fields.ContentOffset.Y);
                var tab = new KeyEvent(Key.Tab, new KeyModifiers());
                screen.Dialog.ProcessKey(tab);
                screen.Dialog.ProcessKey(tab);
                Assert.True(release.HasFocus);
                screen.Dialog.ProcessKey(tab);
                Assert.True(last.HasFocus);
                screen.Dialog.ProcessKey(tab);
                Assert.True(screen.Actions["update"].HasFocus);
                int clicks = 0;
                var update = screen.Actions["update"];
                update.Clicked += () => clicks++;
                for (int y = 0; y < 3; y++)
                    update.MouseEvent(new MouseEvent { X = 3, Y = y, Flags = MouseFlags.Button1Clicked, View = update });
                Assert.Equal(3, clicks);
                screen.SetBusy(true);
                Assert.False(screen.Target.Enabled);
                Assert.False(update.Enabled);
                Assert.True(screen.Cancel.Enabled);
                screen.SetBusy(false);
                Assert.True(update.Enabled);
                Assert.False(screen.Cancel.Enabled);
                Assert.False(screen.Actions["install"].Enabled);
            }
            finally { Application.End(state); }
        }
        finally { Application.Shutdown(); }
    }
}
