using System.Collections.ObjectModel;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using GalNet.Avalonia.GameView.Input;
using GalNet.Avalonia.GameView.Services;
using GalNet.Avalonia.GameView.Settings;
using GalNet.Avalonia.GameView.ViewModels;
using GalNet.Avalonia.Themes;
using GalNet.Avalonia.GameView.Controls;
using GalNet.Game.Controls.Forms;
using GalNet.Presentation.Abstractions.Input;

namespace GeneralTest.Presentation;

[NonParallelizable]
public sealed class PlayerInputTests
{
    [Test]
    public Task OpenPlayerFlyoutBlocksStoryActionsWithoutChangingSharedInteractionState() => Ui(async () =>
    {
        using var settings = Settings();
        var game = new GalNet.Avalonia.GameView.Presentation.GamePresentationState();
        var requests = new List<string>();
        var button = new Button { Content = "More", Flyout = new MenuFlyout { Items = { new MenuItem { Header = "Settings" } } } };
        var root = new Border { Child = button, Classes = { "galnet-player" } };
        root.Styles.Add(new TemplateAppearance().CreateStyles());
        var window = new Window { Width = 600, Height = 400, Content = root };
        window.Styles.Add(new global::Avalonia.Themes.Fluent.FluentTheme());
        using var router = new PlayerInputRouter(root, settings, () => game, new Session(), () => { },
            action => { requests.Add(action); return Task.CompletedTask; });
        window.Show();
        try
        {
            window.UpdateLayout();
            button.Flyout.ShowAt(button);
            await router.DispatchAsync("open.settings");
            Assert.That(requests, Is.Empty);
            Assert.That(game.IsInteractionBlocked, Is.False);
            button.Flyout.Hide();
            await router.DispatchAsync("open.settings");
            Assert.That(requests, Is.EqualTo(new[] { "open.settings" }));
        }
        finally { window.Close(); }
    });

    [Test]
    public async Task ApplicationActionsUseHostCallbackWithStandalonePresentationState()
    {
        using var settings = Settings();
        var state = new GalNet.Avalonia.GameView.Presentation.GamePresentationState();
        var requested = new List<string>();
        var dispatcher = new GameActionDispatcher(settings, () => state, new Session(), action =>
        {
            requested.Add(action);
            return Task.CompletedTask;
        });
        await dispatcher.DispatchAsync("open.save");
        await dispatcher.DispatchAsync("open.load");
        await dispatcher.DispatchAsync("open.settings");
        Assert.That(requested, Is.EqualTo(new[] { "open.save", "open.load", "open.settings" }));
        state.IsInteractionBlocked = true;
        await dispatcher.DispatchAsync("open.save");
        Assert.That(requested, Has.Count.EqualTo(3));
    }

    [Test]
    public async Task OpenGamepadPanelTracksBackendAvailabilityAndNativeFaceLabels()
    {
        await Ui(() =>
        {
            using var settings = Settings();
            settings.SelectedDevice = PlayerInputDevice.Gamepad;
            using var panel = new InputBindingsPanel(settings);
            var root = new Border { Classes = { "galnet-player" }, Child = panel };
            root.Styles.Add(new TemplateAppearance().CreateStyles());
            var window = new Window { Width = 1000, Height = 900, Content = root };
            window.Show();
            try
            {
                window.UpdateLayout();
                var captures = panel.GetVisualDescendants().OfType<InputBindingCapture>().ToArray();
                Assert.That(captures, Is.Not.Empty);
                Assert.That(captures.All(capture => !capture.IsEnabled), Is.True);
                settings.SetGamepadAvailability(true, null);
                settings.SetGamepadDevice("Nintendo", GamepadLayout.Nintendo,
                    new(GamepadButtonLabel.B, GamepadButtonLabel.A, GamepadButtonLabel.Y, GamepadButtonLabel.X));
                Assert.That(captures.Any(capture => capture.IsEnabled && Equals(capture.Content, "B (South)")), Is.True);
                settings.SetGamepadAvailability(false, "Private SDL missing");
                Assert.That(captures.All(capture => !capture.IsEnabled), Is.True);
            }
            finally { window.Close(); }
            return Task.CompletedTask;
        });
    }

    [Test]
    public void RestoreDoesNotMigrateMissingBindingsAndRejectsReservedStart()
    {
        using var settings = Settings();
        var configuration = settings.Configuration;
        configuration.Bindings.Remove("open.history");
        settings.Restore(System.Text.Json.JsonSerializer.Serialize(configuration));
        Assert.That(settings.GetBindings("open.history", PlayerInputDevice.KeyboardMouse), Is.Empty);
        configuration.Bindings["toggle.quick"] = [new(PlayerInputDevice.Gamepad, "Start")];
        settings.Restore(System.Text.Json.JsonSerializer.Serialize(configuration));
        Assert.That(settings.Resolve(PlayerInputDevice.KeyboardMouse, "WheelUp"), Is.EqualTo("open.history"));
        Assert.That(settings.Resolve(PlayerInputDevice.Gamepad, "Start"), Is.Null);
    }
    private static PlayerInputSettings Settings()
    {
        var settings = new PlayerInputSettings();
        settings.CommitAsync = value => { settings.Apply(value); return Task.FromResult(true); };
        return settings;
    }

    [Test]
    public async Task ConflictsCancelKeysAndPersistenceProtectPreviousValues()
    {
        var settings = Settings();
        Assert.That(await settings.SetBindingAsync("toggle.auto", PlayerInputDevice.KeyboardMouse, 0, "H"), Is.False);
        Assert.That(settings.Resolve(PlayerInputDevice.KeyboardMouse, "A"), Is.EqualTo("toggle.auto"));
        Assert.That(await settings.SetBindingAsync("toggle.auto", PlayerInputDevice.KeyboardMouse, 0, "Escape"), Is.False);
        Assert.That(await settings.SetBindingAsync("toggle.auto", PlayerInputDevice.KeyboardMouse, 0, "Shift+MouseX1"), Is.True);
        var restored = Settings();
        restored.Restore(settings.Serialize());
        Assert.That(restored.Resolve(PlayerInputDevice.KeyboardMouse, "Shift+MouseX1"), Is.EqualTo("toggle.auto"));
        restored.Restore("{\"Version\":99}");
        Assert.That(restored.Resolve(PlayerInputDevice.KeyboardMouse, "A"), Is.EqualTo("toggle.auto"));
        restored.Restore("broken json");
        Assert.That(PlayerInputSettings.Validate(restored.Configuration), Is.Null);
    }

    [Test]
    public async Task ConfirmLayoutSwapsPhysicalBindingsAndResetPreservesOtherDevices()
    {
        var settings = Settings();
        await settings.SetLayoutAsync(true);
        Assert.That(settings.EastConfirms, Is.True);
        Assert.That(settings.Resolve(PlayerInputDevice.Gamepad, "East"), Is.EqualTo("advance"));
        Assert.That(await settings.SetBindingAsync("toggle.auto", PlayerInputDevice.Gamepad, 0, "South"), Is.False);
        await settings.SetBindingAsync("toggle.auto", PlayerInputDevice.KeyboardMouse, 0, "Shift+MouseX1");
        await settings.ResetAsync(PlayerInputDevice.Gamepad);
        Assert.That(settings.EastConfirms, Is.False);
        Assert.That(settings.Resolve(PlayerInputDevice.KeyboardMouse, "Shift+MouseX1"), Is.EqualTo("toggle.auto"));
        Assert.That(settings.IsActionAvailable("open.history"), Is.False);
        settings.OpenHistoryAsync = () => Task.CompletedTask;
        Assert.That(settings.IsActionAvailable("open.history"), Is.True);
    }

    [Test]
    public async Task ConcurrentEditsKeepBothChangesAndInvalidGesturesDoNotCommit()
    {
        var settings = Settings();
        settings.CommitAsync = async value => { await Task.Delay(5); settings.Apply(value); return true; };
        await Task.WhenAll(settings.SetBindingAsync("toggle.auto", PlayerInputDevice.KeyboardMouse, 0, "Shift+MouseX1"),
            settings.SetBindingAsync("toggle.quick", PlayerInputDevice.KeyboardMouse, 0, "Control+K"));
        Assert.That(settings.Resolve(PlayerInputDevice.KeyboardMouse, "Shift+MouseX1"), Is.EqualTo("toggle.auto"));
        Assert.That(settings.Resolve(PlayerInputDevice.KeyboardMouse, "Control+K"), Is.EqualTo("toggle.quick"));
        Assert.That(await settings.SetBindingAsync("toggle.auto", PlayerInputDevice.KeyboardMouse, 0, "not-a-key"), Is.False);
        Assert.That(await settings.SetBindingAsync("toggle.auto", PlayerInputDevice.Gamepad, 0, "A+Keyboard"), Is.False);
    }

    [Test]
    public async Task GamepadNavigationCanActivateCaptureAndUsesConfiguredCancel()
    {
        await Ui(async () =>
        {
            var settings = Settings();
            await settings.SetLayoutAsync(true);
            var capture = new InputBindingCapture(settings, "toggle.quick", PlayerInputDevice.Gamepad, 0);
            var root = new Border { Child = capture };
            var window = new Window { Content = root };
            using var router = new PlayerInputRouter(root, settings, () => null, new Session(), () => { });
            window.Show();
            try
            {
                capture.Focus();
                settings.ObserveGamepad(new HashSet<string> { "East" });
                settings.ObserveGamepad(new HashSet<string>());
                Assert.That(settings.IsCapturing, Is.True);
                settings.ObserveGamepad(new HashSet<string> { "South" });
                Assert.That(settings.IsCapturing, Is.False);
                Assert.That(settings.GetBindings("toggle.quick", PlayerInputDevice.Gamepad), Is.Empty);
            }
            finally { window.Close(); }
        });
    }

    [Test]
    public async Task DisabledPlayerContentDoesNotReceiveGamepadActionsBehindAModal()
    {
        await Ui(() =>
        {
            var settings = Settings();
            var back = 0;
            var root = new Border { Child = new Button { Content = "Underlying page" } };
            var window = new Window { Content = root };
            using var router = new PlayerInputRouter(root, settings, () => null, new Session(), () => back++);
            window.Show();
            try
            {
                root.IsEnabled = false;
                settings.ObserveGamepad(new HashSet<string> { "East" });
                settings.ObserveGamepad(new HashSet<string>());
                Assert.That(back, Is.Zero);
                root.IsEnabled = true;
                settings.ObserveGamepad(new HashSet<string> { "East" });
                settings.ObserveGamepad(new HashSet<string>());
                Assert.That(back, Is.EqualTo(1));
            }
            finally { window.Close(); }
            return Task.CompletedTask;
        });
    }

    [TestCase("Classic")]


    public async Task OperationCategoryMountsAndReleasesCaptureInEveryTheme(string theme)
    {
        await Ui(async () =>
        {
            var settings = Settings();
            settings.GamepadSupported = true;
            settings.LastDevice = PlayerInputDevice.Gamepad;
            InputBindingsPanel? panel = null;
            var item = new CustomSetting<PlayerInputConfiguration>("input", "Input", settings.Configuration,
                () => settings.Configuration, (_, _) => Task.CompletedTask, _ =>
                {
                    panel = new InputBindingsPanel(settings);
                    return new FieldEditorLease(panel, panel.Dispose);
                })
            { IsFullWidth = true };
            var view = new SettingsCategories { Categories = [new("operation", "Operation", [item])] };
            var border = new Border { Classes = { "galnet-player" }, Child = view };
            border.Styles.Add((theme switch { "Minimal" => new TemplateAppearance().CreateStyles(), "Paper" => new TemplateAppearance().CreateStyles(), _ => new TemplateAppearance().CreateStyles() }));
            var window = new Window { Width = 1280, Height = 720, Content = border };
            window.Show();
            try
            {
                window.UpdateLayout();
                Assert.That(panel, Is.Not.Null);
                var tabs = panel!.GetVisualDescendants().OfType<TabControl>().Single();
                Assert.That(tabs.ItemCount, Is.EqualTo(3));
                Assert.That(tabs.SelectedIndex, Is.EqualTo(1));
                tabs.SelectedIndex = 0;
                window.UpdateLayout();
                var capture = panel.GetVisualDescendants().OfType<InputBindingCapture>().First();
                capture.BeginCapture();
                Assert.That(settings.IsCapturing, Is.True);
                window.Content = null;
                Assert.That(settings.IsCapturing, Is.False);
                settings.ObserveGamepad(new HashSet<string> { "LB" });
            }
            finally { window.Close(); }
            await Task.CompletedTask;
        });
    }

    [TestCase("Classic")]


    public async Task BindingFieldsHaveARealButtonTemplateAndBackgroundHoverFeedback(string theme)
    {
        await Ui(async () =>
        {
            using var settings = Settings();
            using var panel = new InputBindingsPanel(settings);
            var root = new Border { Classes = { "galnet-player" }, Child = panel };
            root.Styles.Add(theme switch
            {
                "Minimal" => new TemplateAppearance().CreateStyles(),
                "Paper" => new TemplateAppearance().CreateStyles(),
                _ => new TemplateAppearance().CreateStyles()
            });
            var window = new Window { Content = root, Width = 1280, Height = 1000 };
            window.Show();
            try
            {
                window.UpdateLayout();
                var capture = panel.GetVisualDescendants().OfType<InputBindingCapture>().Single(control => Equals(control.Content, "Control"));
                Assert.That(capture.Template, Is.Not.Null, "Derived capture buttons must inherit the Button template.");
                Assert.That(capture.BorderThickness, Is.EqualTo(new Thickness(1)));
                Assert.That(capture.GetVisualDescendants().OfType<ContentPresenter>().Any(presenter => presenter.BorderThickness.Left > 0), Is.True);
                Assert.That(panel.GetVisualDescendants().OfType<Border>().Any(border => border.Classes.Contains("player-setting-row")), Is.False);
                var point = capture.TranslatePoint(new(capture.Bounds.Width / 2, capture.Bounds.Height / 2), window)!.Value;
                var before = ((global::Avalonia.Media.ISolidColorBrush)capture.Background!).Color;
                var foreground = ((global::Avalonia.Media.ISolidColorBrush)capture.Foreground!).Color;
                window.MouseMove(point);
                Assert.That(capture.IsPointerOver, Is.True);
                Assert.That(((global::Avalonia.Media.ISolidColorBrush)capture.Background!).Color, Is.Not.EqualTo(before));
                Assert.That(root.TryFindResource("GalNet.Brush.ControlHover", out var hover), Is.True);
                var hoverColor = ((global::Avalonia.Media.ISolidColorBrush)hover!).Color;
                Assert.That(((global::Avalonia.Media.ISolidColorBrush)capture.Background!).Color, Is.EqualTo(hoverColor));
                var presenter = capture.GetVisualDescendants().OfType<ContentPresenter>().First();
                Assert.That(((global::Avalonia.Media.ISolidColorBrush)presenter.Background!).Color, Is.EqualTo(hoverColor));
                Assert.That(((global::Avalonia.Media.ISolidColorBrush)capture.GetVisualDescendants().OfType<TextBlock>().First().Foreground!).Color,
                    Is.EqualTo(foreground), "The rendered label keeps its foreground on hover.");
                var directory = Environment.GetEnvironmentVariable("GALNET_THEME_CAPTURE_DIR");
                if (!string.IsNullOrWhiteSpace(directory))
                {
                    root.TryFindResource("GalNet.Brush.Background", out var background);
                    root.Background = (global::Avalonia.Media.IBrush)background!;
                    Directory.CreateDirectory(directory);
                    AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                    using var bitmap = window.CaptureRenderedFrame();
                    bitmap!.Save(Path.Combine(directory, theme + "-InputBindingFields.png"));
                }
            }
            finally { window.Close(); }
            await Task.CompletedTask;
        });
    }

    [Test]
    public async Task KeyboardAndMouseUseSameCaptureAndEscapeDoesNotChangeValue()
    {
        await Ui(async () =>
        {
            var settings = Settings();
            await settings.SetBindingAsync("toggle.ui", PlayerInputDevice.KeyboardMouse, 1, null);
            var capture = new InputBindingCapture(settings, "toggle.auto", PlayerInputDevice.KeyboardMouse, 0);
            var window = new Window { Width = 700, Height = 400, Content = capture };
            window.Show();
            try
            {
                capture.Focus();
                capture.BeginCapture();
                window.KeyPress(Key.K, RawInputModifiers.Control, PhysicalKey.K, null);
                window.KeyRelease(Key.K, RawInputModifiers.Control, PhysicalKey.K, null);
                Assert.That(settings.Resolve(PlayerInputDevice.KeyboardMouse, "Control+K"), Is.EqualTo("toggle.auto"));
                capture.BeginCapture();
                window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
                Assert.That(settings.IsCapturing, Is.False);
                Assert.That(settings.Resolve(PlayerInputDevice.KeyboardMouse, "Control+K"), Is.EqualTo("toggle.auto"));
                capture.BeginCapture();
                window.MouseDown(new(100, 100), MouseButton.Right);
                window.MouseUp(new(100, 100), MouseButton.Right);
                Assert.That(settings.Resolve(PlayerInputDevice.KeyboardMouse, "MouseRight"), Is.EqualTo("toggle.auto"));
            }
            finally { window.Close(); }
            await Task.CompletedTask;
        });
    }

    [Test]
    public async Task GamepadChordCommitsOnceAndCancelKeepsPreviousBinding()
    {
        await Ui(async () =>
        {
            var settings = Settings();
            var capture = new InputBindingCapture(settings, "toggle.quick", PlayerInputDevice.Gamepad, 0);
            var window = new Window { Content = capture };
            window.Show();
            try
            {
                capture.BeginCapture();
                settings.ObserveGamepad(new HashSet<string> { "LB" });
                settings.ObserveGamepad(new HashSet<string> { "LB", "North" });
                settings.ObserveGamepad(new HashSet<string>());
                Assert.That(settings.Resolve(PlayerInputDevice.Gamepad, "LB+North"), Is.EqualTo("toggle.quick"));
                capture.BeginCapture();
                settings.ObserveGamepad(new HashSet<string> { "East" });
                Assert.That(settings.IsCapturing, Is.False);
                Assert.That(settings.Resolve(PlayerInputDevice.Gamepad, "LB+North"), Is.EqualTo("toggle.quick"));
            }
            finally { window.Close(); }
            await Task.CompletedTask;
        });
    }

    [Test]
    public async Task RouterDoesNotRepeatOrExecuteOnAnotherPageAndHistoryIsAnOptionalHook()
    {
        await Ui(async () =>
        {
            var settings = Settings();
            var game = new GalNet.Avalonia.GameView.Presentation.GamePresentationState();
            GalNet.Avalonia.GameView.Presentation.GamePresentationState? active = game;
            var surface = new Border { Focusable = true };
            var window = new Window { Content = surface };
            using var router = new PlayerInputRouter(surface, settings, () => active, new Session(), () => { });
            window.Show();
            try
            {
                surface.Focus();
                window.KeyPress(Key.H, RawInputModifiers.None, PhysicalKey.H, null);
                window.KeyPress(Key.H, RawInputModifiers.None, PhysicalKey.H, null);
                Assert.That(game.IsUiHidden, Is.True);
                window.KeyRelease(Key.H, RawInputModifiers.None, PhysicalKey.H, null);
                active = null;
                window.KeyPress(Key.H, RawInputModifiers.None, PhysicalKey.H, null);
                Assert.That(game.IsUiHidden, Is.True);
                active = game;
                var opened = 0;
                settings.OpenHistoryAsync = () => { opened++; return Task.CompletedTask; };
                await router.DispatchAsync("open.history");
                Assert.That(opened, Is.EqualTo(1));
            }
            finally { window.Close(); }
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task GameplayShortcutWorksWithWindowOrToolbarFocus(bool toolbarFocus)
    {
        await Ui(async () =>
        {
            using var settings = Settings();
            var game = new GalNet.Avalonia.GameView.Presentation.GamePresentationState();
            var toolbar = new Button { Content = "Toolbar" };
            var surface = new Border { Child = toolbar };
            var window = new Window { Content = surface };
            using var router = new PlayerInputRouter(surface, settings, () => game, new Session(), () => { });
            window.Show();
            try
            {
                if (toolbarFocus) Assert.That(toolbar.Focus(), Is.True);
                else window.Focus();
                window.KeyPress(Key.H, RawInputModifiers.None, PhysicalKey.H, null);
                Assert.That(game.IsUiHidden, Is.True, "Gameplay shortcuts must not depend on focusing the scene.");
                window.KeyRelease(Key.H, RawInputModifiers.None, PhysicalKey.H, null);
            }
            finally { window.Close(); }
            await Task.CompletedTask;
        });
    }
    [TestCase("textbox")]
    [TestCase("combobox")]
    [TestCase("slider")]
    [TestCase("host-button")]
    public async Task WindowListenerDoesNotStealEditorOrHostInput(string kind)
    {
        await Ui(async () =>
        {
            using var settings = Settings();
            Control control = kind switch
            {
                "textbox" => new TextBox(),
                "combobox" => new ComboBox(),
                "slider" => new Slider(),
                _ => new Button()
            };
            var root = new Border { Child = kind == "host-button" ? null : control };
            var host = new StackPanel { Children = { root } };
            if (kind == "host-button") host.Children.Add(control);
            var window = new Window { Content = host };
            var actions = new List<string>();
            using var listener = new KeyboardMouseShortcutListener(root, settings, () => true,
                action => { actions.Add(action); return Task.CompletedTask; }, () => { });
            window.Show();
            try
            {
                Assert.That(control.Focus(), Is.True);
                Stroke(window, Key.H, PhysicalKey.H);
                Assert.That(actions, Is.Empty);
            }
            finally { window.Close(); }
            await Task.CompletedTask;
        });
    }

    [Test]
    public async Task ToolbarRetainsNativeActivationAndPointerInput()
    {
        await Ui(async () =>
        {
            using var settings = Settings();
            var button = new Button { Content = "Toolbar" };
            var root = new Border { Classes = { "galnet-player" }, Child = button };
            root.Styles.Add(new TemplateAppearance().CreateStyles());
            var window = new Window { Content = root, Width = 700, Height = 400 };
            var actions = new List<string>();
            var clicked = 0;
            button.Click += (_, _) => clicked++;
            using var listener = new KeyboardMouseShortcutListener(root, settings, () => true,
                action => { actions.Add(action); return Task.CompletedTask; }, () => { });
            window.Show();
            try
            {
                Assert.That(button.Focus(), Is.True);
                Stroke(window, Key.Space, PhysicalKey.Space);
                Assert.That(clicked, Is.EqualTo(1));
                window.UpdateLayout();
                var point = button.TranslatePoint(new(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;
                window.MouseMove(point);
                window.MouseDown(point, MouseButton.Left);
                window.MouseUp(point, MouseButton.Left);
                Assert.That(clicked, Is.EqualTo(2));
                window.MouseDown(point, MouseButton.Middle);
                window.MouseUp(point, MouseButton.Middle);
                Assert.That(actions, Is.Empty, "Toolbar mouse events must remain UI input.");
                Stroke(window, Key.H, PhysicalKey.H);
                Assert.That(actions, Is.EqualTo(new[] { "toggle.ui" }));
            }
            finally { window.Close(); }
            await Task.CompletedTask;
        });
    }

    [Test]
    public async Task CaptureWinsOverWindowShortcutAndReturnsToGameplayAfterRelease()
    {
        await Ui(async () =>
        {
            using var settings = Settings();
            var capture = new InputBindingCapture(settings, "toggle.ui", PlayerInputDevice.KeyboardMouse, 0);
            var root = new Border { Child = capture };
            var window = new Window { Content = root };
            var game = new GalNet.Avalonia.GameView.Presentation.GamePresentationState();
            using var router = new PlayerInputRouter(root, settings, () => game, new Session(), () => { });
            window.Show();
            try
            {
                capture.Focus();
                capture.BeginCapture();
                Stroke(window, Key.H, PhysicalKey.H);
                Assert.That(game.IsUiHidden, Is.False);
                Assert.That(settings.IsCapturing, Is.False);
                Stroke(window, Key.H, PhysicalKey.H);
                Assert.That(game.IsUiHidden, Is.True);
            }
            finally { window.Close(); }
            await Task.CompletedTask;
        });
    }

    [Test]
    public async Task ListenerFollowsReattachmentAndDisposesWithoutDuplicateSubscriptions()
    {
        await Ui(async () =>
        {
            using var settings = Settings();
            var root = new Border { Focusable = true };
            var first = new Window { Content = root };
            var second = new Window();
            var actions = new List<string>();
            using var listener = new KeyboardMouseShortcutListener(root, settings, () => true,
                action => { actions.Add(action); return Task.CompletedTask; }, () => { });
            first.Show();
            second.Show();
            try
            {
                root.Focus();
                Stroke(first, Key.H, PhysicalKey.H);
                first.Content = null;
                first.Focus();
                Stroke(first, Key.H, PhysicalKey.H);
                Assert.That(actions.Count, Is.EqualTo(1));
                second.Content = root;
                root.Focus();
                Stroke(second, Key.H, PhysicalKey.H);
                Assert.That(actions.Count, Is.EqualTo(2));
                listener.Dispose();
                Stroke(second, Key.H, PhysicalKey.H);
                Assert.That(actions.Count, Is.EqualTo(2));
            }
            finally { first.Close(); second.Close(); }
            await Task.CompletedTask;
        });
    }

    [Test]
    public async Task HeldModifierDoesNotLeakThroughChordsFocusChangesOrDetach()
    {
        await Ui(async () =>
        {
            using var settings = Settings();
            await settings.SetBindingAsync("toggle.ui", PlayerInputDevice.KeyboardMouse, 0, "Control+H");
            var root = new Border { Focusable = true };
            var editor = new TextBox();
            var host = new StackPanel { Children = { root, editor } };
            var window = new Window { Content = host };
            var actions = new List<string>();
            var held = false;
            using var listener = new KeyboardMouseShortcutListener(root, settings, () => true,
                action => { actions.Add(action); held = action == "hold.quick"; return Task.CompletedTask; }, () => held = false);
            window.Show();
            try
            {
                root.Focus();
                window.KeyPress(Key.LeftCtrl, RawInputModifiers.Control, PhysicalKey.ControlLeft, null);
                Assert.That(held, Is.True);
                window.KeyPress(Key.H, RawInputModifiers.Control, PhysicalKey.H, null);
                Assert.That(held, Is.False);
                window.KeyRelease(Key.H, RawInputModifiers.Control, PhysicalKey.H, null);
                window.KeyRelease(Key.LeftCtrl, RawInputModifiers.None, PhysicalKey.ControlLeft, null);
                await Task.Delay(220);
                Assert.That(actions, Is.EqualTo(new[] { "hold.quick", "toggle.ui" }));
                actions.Clear();
                window.KeyPress(Key.LeftCtrl, RawInputModifiers.Control, PhysicalKey.ControlLeft, null);
                Assert.That(held, Is.True);
                editor.Focus();
                await Task.Delay(220);
                Assert.That(held, Is.False);
                Assert.That(actions, Is.EqualTo(new[] { "hold.quick" }));
                actions.Clear();
                window.KeyRelease(Key.LeftCtrl, RawInputModifiers.None, PhysicalKey.ControlLeft, null);
                root.Focus();
                window.KeyPress(Key.LeftCtrl, RawInputModifiers.Control, PhysicalKey.ControlLeft, null);
                Assert.That(held, Is.True);
                window.KeyRelease(Key.LeftCtrl, RawInputModifiers.None, PhysicalKey.ControlLeft, null);
                Assert.That(held, Is.False);
                window.KeyPress(Key.LeftCtrl, RawInputModifiers.Control, PhysicalKey.ControlLeft, null);
                Assert.That(held, Is.True);
                host.Children.Remove(root);
                Assert.That(held, Is.False);
            }
            finally { window.Close(); }
        });
    }

    [Test]
    public async Task HoldActionSupportsConfiguredModifierChordsAndReleasesOnKeyUp()
    {
        await Ui(async () =>
        {
            using var settings = Settings();
            Assert.That(await settings.SetBindingAsync("hold.quick", PlayerInputDevice.KeyboardMouse, 0, "Control+K"), Is.True);
            var root = new Border { Focusable = true };
            var window = new Window { Content = root };
            var held = false;
            using var listener = new KeyboardMouseShortcutListener(root, settings, () => true,
                action => { held = action == "hold.quick"; return Task.CompletedTask; }, () => held = false);
            window.Show();
            try
            {
                root.Focus();
                window.KeyPress(Key.LeftCtrl, RawInputModifiers.Control, PhysicalKey.ControlLeft, null);
                window.KeyPress(Key.K, RawInputModifiers.Control, PhysicalKey.K, null);
                Assert.That(held, Is.True);
                window.KeyRelease(Key.K, RawInputModifiers.Control, PhysicalKey.K, null);
                Assert.That(held, Is.False);
                window.KeyRelease(Key.LeftCtrl, RawInputModifiers.None, PhysicalKey.ControlLeft, null);
            }
            finally { window.Close(); }
        });
    }

    [Test]
    public async Task DispatcherBlocksStoryActionsWhileChoiceOrSkipPromptIsOpen()
    {
        using var settings = Settings();
        var game = new GalNet.Avalonia.GameView.Presentation.GamePresentationState();
        var dispatcher = new GameActionDispatcher(settings, () => game, new Session());
        game.IsChoiceVisible = true;
        await dispatcher.DispatchAsync("toggle.ui");
        Assert.That(game.IsUiHidden, Is.False);
        game.IsChoiceVisible = false;
        game.IsSkipConfirmationOpen = true;
        await dispatcher.DispatchAsync("toggle.ui");
        Assert.That(game.IsUiHidden, Is.False);
        game.IsSkipConfirmationOpen = false;
        await dispatcher.DispatchAsync("toggle.ui");
        Assert.That(game.IsUiHidden, Is.True);
    }

    [TestCase("Classic")]


    public async Task GameplaySurfaceDispatchesKeyboardMouseAndUpdatedBindingsInEveryTheme(string theme)
    {
        await Ui(async () =>
        {
            using var settings = Settings();
            await settings.SetBindingAsync("advance", PlayerInputDevice.KeyboardMouse, 1, "MouseMiddle");
            var game = new GalNet.Avalonia.GameView.Presentation.GamePresentationState() { Input = settings };
            var page = new GalNet.Avalonia.GameView.Page.GamePage { Presentation = game };
            var root = new Border { Classes = { "galnet-player" }, Child = page };
            root.Styles.Add(theme switch
            {
                "Minimal" => new TemplateAppearance().CreateStyles(),
                "Paper" => new TemplateAppearance().CreateStyles(),
                _ => new TemplateAppearance().CreateStyles()
            });
            var window = new Window { Content = root, Width = 1280, Height = 720 };
            var advances = 0;
            var screenshots = 0;
            game.AdvanceRequested += () => advances++;
            game.ScreenshotRequested += () => screenshots++;
            using var router = new PlayerInputRouter(root, settings, () => game, new Session(), () => { });
            window.Show();
            try
            {
                window.Focus();
                Stroke(window, Key.Space, PhysicalKey.Space);
                Stroke(window, Key.F12, PhysicalKey.F12);
                Assert.That(advances, Is.EqualTo(1));
                Assert.That(screenshots, Is.EqualTo(1));
                Stroke(window, Key.H, PhysicalKey.H);
                Assert.That(game.IsUiHidden, Is.True);
                Stroke(window, Key.Space, PhysicalKey.Space);
                Assert.That(game.IsUiHidden, Is.False);
                Assert.That(advances, Is.EqualTo(1), "Restoring hidden UI must not also advance dialogue.");
                Assert.That(await settings.SetBindingAsync("toggle.ui", PlayerInputDevice.KeyboardMouse, 0, "Control+K"), Is.True);
                Stroke(window, Key.H, PhysicalKey.H);
                Assert.That(game.IsUiHidden, Is.False);
                window.KeyPress(Key.K, RawInputModifiers.Control, PhysicalKey.K, null);
                window.KeyRelease(Key.K, RawInputModifiers.Control, PhysicalKey.K, null);
                Assert.That(game.IsUiHidden, Is.True);
                window.UpdateLayout();
                window.MouseMove(new(640, 200));
                window.MouseDown(new(640, 200), MouseButton.Middle);
                window.MouseUp(new(640, 200), MouseButton.Middle);
                Assert.That(game.IsUiHidden, Is.False);
            }
            finally { window.Close(); }
        });
    }

    private static void Stroke(Window window, Key key, PhysicalKey physicalKey)
    {
        window.KeyPress(key, RawInputModifiers.None, physicalKey, null);
        window.KeyRelease(key, RawInputModifiers.None, physicalKey, null);
    }

    private static Task Ui(Func<Task> action) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(GeneralTest.Integration.ScreenshotTestApplication).Assembly)
        .Dispatch<bool>(async () => { await action(); Dispatcher.UIThread.RunJobs(); return true; }, TestContext.CurrentContext.CancellationToken);

    [Test]
    public async Task TouchCaptureLossDoesNotPoisonTheNextGesture()
    {
        await Ui(async () =>
        {
            var settings = Settings();
            var actions = new List<string>();
            var surface = new Border();
            var window = new Window { Width = 700, Height = 400, Content = surface };
            using var touch = new TouchInputRecognizer(surface, settings, () => true, action => { actions.Add(action); return Task.CompletedTask; });
            window.Show();
            try
            {
                var interrupted = new Pointer(11, PointerType.Touch, true);
                interrupted.Capture(surface);
                Press(surface, interrupted, new(100, 100));
                interrupted.Capture(null);
                var next = new Pointer(12, PointerType.Touch, true);
                Press(surface, next, new(100, 100));
                Release(surface, next, new(100, 100));
                Assert.That(actions, Is.EqualTo(new[] { "advance" }));
            }
            finally { window.Close(); }
        });
    }

    [Test]
    public async Task TouchGesturesDoNotAlsoDispatchTheSingleTap()
    {
        await Ui(async () =>
        {
            var settings = Settings();
            await settings.SetBindingAsync("toggle.auto", PlayerInputDevice.Touch, 0, "DoubleTap");
            var actions = new List<string>();
            var surface = new Border();
            var window = new Window { Width = 700, Height = 400, Content = surface };
            using var touch = new TouchInputRecognizer(surface, settings, () => true, action => { actions.Add(action); return Task.CompletedTask; });
            window.Show();
            try
            {
                var first = new Pointer(1, PointerType.Touch, true);
                var second = new Pointer(2, PointerType.Touch, false);
                Press(surface, first, new(100, 100));
                Release(surface, first, new(100, 100));
                Press(surface, second, new(100, 100));
                Release(surface, second, new(100, 100));
                Assert.That(actions, Is.EqualTo(new[] { "toggle.auto" }));
                actions.Clear();
                Press(surface, first, new(100, 100));
                Press(surface, second, new(120, 100));
                Release(surface, first, new(100, 100));
                Release(surface, second, new(120, 100));
                Assert.That(actions, Is.EqualTo(new[] { "toggle.ui" }));
            }
            finally { window.Close(); }
        });
    }
    private static void Press(Control root, Pointer pointer, global::Avalonia.Point point) => root.RaiseEvent(new PointerPressedEventArgs(
        root, pointer, root, point, 0, new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed), KeyModifiers.None, 1));
    private static void Release(Control root, Pointer pointer, global::Avalonia.Point point) => root.RaiseEvent(new PointerReleasedEventArgs(
        root, pointer, root, point, 0, new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased), KeyModifiers.None, MouseButton.Left));

    private sealed class Session : IGameSessionService
    {
        public event PropertyChangedEventHandler? PropertyChanged { add { } remove { } }
        public string GameTitle => "Test";
        public string StatusMessage => "";
        public bool IsReady => true;
        public bool IsPlaying => true;
        public bool CanContinue => false;
        public ReadOnlyObservableCollection<GameSaveSlot> SaveSlots { get; } = new(new());
        public Task StartNewGameAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task ContinueAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task StopAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task SaveAsync(int slotIndex, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task LoadAsync(int slotIndex, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
