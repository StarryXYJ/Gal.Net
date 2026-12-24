using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Chrome;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using GeneralTest.Integration;
using Ursa.Controls;
#if GALNET_GAME_DEBUG
using GalNet.Avalonia.Debugging;
using GalNet.Avalonia.Debugging.Views;
using GalNet.Avalonia.GameHost;
using GalNet.Avalonia.GameView.MarkupExtensions;
using Microsoft.Extensions.DependencyInjection;
#endif

namespace GalNet.IntegrationTests;

[NonParallelizable]
public sealed class CrossPlatformWindowChromeTests
{
    [TestCase(false)]
    [TestCase(true)]
    public async Task MainWindowUsesUrsaAndThePlayerCaptionPalette(bool darkHost)
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(ScreenshotTestApplication).Assembly);
        await session.Dispatch<bool>(() =>
        {
            var semi = new Semi.Avalonia.SemiTheme();
            var ursa = new StyleInclude(new Uri("avares://GalNet.Sample.CrossPlatform/"))
            {
                Source = new Uri("avares://GalNet.Sample.CrossPlatform/Styles/UrsaPlayerTheme.axaml")
            };
            Application.Current!.Styles.Add(semi);
            Application.Current.Styles.Add(ursa);
            var window = new GalNet.GameApp.Views.MainWindow
            {
                RequestedThemeVariant = darkHost ? ThemeVariant.Dark : ThemeVariant.Light
            };
            try
            {
                window.Show();
                window.UpdateLayout();

                Assert.That(window.GetType().BaseType, Is.EqualTo(typeof(UrsaWindow)));
                Assert.That(window.ExtendClientAreaToDecorationsHint, Is.True);
                Assert.That(window.WindowDecorations, Is.EqualTo(WindowDecorations.Full));
                Assert.That(window.WindowDecorationsTheme, Is.Not.Null);
                Assert.That(window.FindResource(typeof(Pagination)), Is.InstanceOf<ControlTheme>());
                Assert.That(window.FindResource(typeof(Skeleton)), Is.InstanceOf<ControlTheme>());
                Assert.That(window.FindResource(typeof(UrsaView)), Is.InstanceOf<ControlTheme>());
                Assert.That(window.FindResource(typeof(OverlayDialogHost)), Is.InstanceOf<ControlTheme>());
                Assert.That(window.FindResource(typeof(CustomDialogControl)), Is.InstanceOf<ControlTheme>());
                Assert.That(window.FindResource("STRING_PAGINATION_JUMP_TO"), Is.EqualTo("Jump to page"));
                Assert.That(window.IsMinimizeButtonVisible && window.IsRestoreButtonVisible && window.IsCloseButtonVisible, Is.True);
                var titleBar = window.GetVisualDescendants().OfType<TitleBar>().Single();
                Assert.That(WindowDecorationProperties.GetElementRole(titleBar), Is.EqualTo(WindowDecorationsElementRole.TitleBar));
                var foreground = (ISolidColorBrush)window.FindResource("CaptionButtonForeground")!;
                var palette = (ISolidColorBrush)window.FindResource("GalNet.Brush.TextPrimary")!;
                Assert.That(foreground.Color, Is.EqualTo(palette.Color));
                var hover = (ISolidColorBrush)window.FindResource("CaptionButtonPointeroverBackground")!;
                Assert.That(hover.Color, Is.EqualTo(palette.Color));
                Assert.That(hover.Opacity, Is.EqualTo(.08));
                Assert.That(((ISolidColorBrush)window.FindResource("CaptionButtonClosePointeroverBackground")!).Color,
                    Is.EqualTo(Color.Parse("#C42B1C")));
            }
            finally
            {
                window.Close();
                Application.Current.Styles.Remove(ursa);
                Application.Current.Styles.Remove(semi);
            }

            return Task.FromResult(true);
        }, TestContext.CurrentContext.CancellationToken);
    }

#if GALNET_GAME_DEBUG
    [TestCase(false)]
    [TestCase(true)]
    public async Task DesktopSampleKeepsDiagnosticsInTheUrsaTitleBarBeforeGameStartup(bool darkHost)
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(ScreenshotTestApplication).Assembly);
        await session.Dispatch<bool>(async () =>
        {
            await using var host = await AvaloniaPlayerHost.CreateAsync(
                GalNet.GameApp.SampleCustomization.CreateHostOptions(), services =>
                {
                    GalNet.GameApp.SampleCustomization.ConfigureServices(services);
                    services.AddGameDebugTools(new() { RestartAsync = _ => Task.CompletedTask }, new());
                });
            var semi = new Semi.Avalonia.SemiTheme();
            var ursa = new Ursa.Themes.Semi.UrsaSemiTheme();
            Application.Current!.Styles.Add(semi);
            Application.Current.Styles.Add(ursa);
            var window = new GalNet.GameApp.Views.MainWindow();
            window.AttachDebugServices(host.Services);
            window.RequestedThemeVariant = darkHost ? ThemeVariant.Dark : ThemeVariant.Light;
            try
            {
                window.Show();
                window.UpdateLayout();
                var model = host.Services.GetRequiredService<GameDebugViewModel>();
                var menu = (DebugMenuView)window.LeftContent!;
                Assert.That(menu.IsVisible && menu.IsEnabled, Is.True, "Startup errors must not hide diagnostic logs.");
                Assert.That(model.IsGameReady, Is.False);
                Assert.That(menu.Bounds.Width, Is.GreaterThan(0).And.LessThan(window.ClientSize.Width / 2),
                    "The debug menu belongs in Ursa LeftContent, not a full-width game-content row.");
                Assert.That(((ISolidColorBrush)menu.Background!).Color,
                    Is.EqualTo(((ISolidColorBrush)window.FindResource("GalNet.Brush.Background")!).Color));
                var header = (MenuItem)menu.Items[0]!;
                AssertCaptionHighlight(window, header);
                var text = host.Services.GetRequiredService<IPlayerLocalization>();
                var actions = header.Items.OfType<MenuItem>().ToArray();
                var clear = actions.Single(item => (string?)item.Header == text.GetString("Debug.ClearPlayerState").Value);
                var saves = actions.Single(item => (string?)item.Header == text.GetString("Debug.Save").Value);
                Assert.That(clear.IsEnabled || saves.IsEnabled, Is.False);
                model.ShowLogCommand.Execute(null);
                var logs = window.OwnedWindows.OfType<DebugLogWindow>().Single();
                Assert.That(logs.IsVisible, Is.True);
                model.IsGameReady = true;
                window.UpdateLayout();
                Assert.That(clear.IsEnabled && saves.IsEnabled, Is.True);

                if (window is GalNet.GameApp.Views.MainWindow desktop)
                {
                    desktop.DetachDebugServices();
                    Assert.That(logs.IsVisible, Is.False);
                    Assert.That(desktop.LeftContent, Is.Null);
                    model.ShowLogCommand.Execute(null);
                    Assert.That(desktop.OwnedWindows.OfType<DebugLogWindow>(), Is.Empty);
                    desktop.AttachDebugServices(host.Services);
                    model.ShowLogCommand.Execute(null);
                    Assert.That(desktop.OwnedWindows.OfType<DebugLogWindow>().ToArray(), Has.Length.EqualTo(1));
                }
                else logs.Close();
            }
            finally
            {
                window.Close();
                Application.Current.Styles.Remove(ursa);
                Application.Current.Styles.Remove(semi);
            }
            return true;
        }, TestContext.CurrentContext.CancellationToken);
    }

    private static void AssertCaptionHighlight(Window window, MenuItem header)
    {
        var surface = header.GetVisualDescendants().OfType<Border>().First(control => control.Name == "PART_LayoutRoot");
        var text = header.GetVisualDescendants().OfType<global::Avalonia.Controls.Presenters.ContentPresenter>()
            .First(control => control.Name == "PART_HeaderPresenter");
        var foreground = ((ISolidColorBrush)text.Foreground!).Color;
        var point = header.TranslatePoint(new Point(header.Bounds.Width / 2, header.Bounds.Height / 2), window)!.Value;
        var away = new Point(window.ClientSize.Width / 2, window.ClientSize.Height / 2);
        window.MouseMove(point);
        window.UpdateLayout();
        AssertHighlight("CaptionButtonPointeroverBackground");
        window.MouseDown(point, MouseButton.Left);
        window.UpdateLayout();
        AssertHighlight("CaptionButtonPressedBackground");
        window.MouseUp(point, MouseButton.Left);
        header.IsSubMenuOpen = true;
        window.MouseMove(away);
        window.UpdateLayout();
        AssertHighlight("CaptionButtonPointeroverBackground");
        header.IsSubMenuOpen = false;
        header.IsSelected = false;
        window.UpdateLayout();

        void AssertHighlight(string captionResource)
        {
            var expected = (ISolidColorBrush)window.FindResource(captionResource)!;
            var actual = (ISolidColorBrush)surface.Background!;
            Assert.That(actual.Color, Is.EqualTo(expected.Color));
            Assert.That(actual.Opacity, Is.EqualTo(expected.Opacity));
            Assert.That(((ISolidColorBrush)text.Foreground!).Color, Is.EqualTo(foreground));
        }
    }
#endif
}
