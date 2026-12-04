using MissingGalleryPageViewModel = GalNet.Sample.CrossPlatform.ViewModels.MissingGalleryPageViewModel;
using AudioGalleryPageViewModel = GalNet.Sample.CrossPlatform.ViewModels.AudioGalleryPageViewModel;
using VideoGalleryPlayerPageViewModel = GalNet.Sample.CrossPlatform.ViewModels.VideoGalleryPlayerPageViewModel;
using CgGalleryImagePageViewModel = GalNet.Sample.CrossPlatform.ViewModels.CgGalleryImagePageViewModel;
using VideoGalleryPageViewModel = GalNet.Sample.CrossPlatform.ViewModels.VideoGalleryPageViewModel;
using CgGalleryPageViewModel = GalNet.Sample.CrossPlatform.ViewModels.CgGalleryPageViewModel;
using GalleryPageViewModel = GalNet.Sample.CrossPlatform.ViewModels.GalleryPageViewModel;
using AboutPageViewModel = GalNet.Sample.CrossPlatform.ViewModels.AboutPageViewModel;
using SettingsPageViewModel = GalNet.Sample.CrossPlatform.ViewModels.SettingsPageViewModel;
using SaveSlotsPageViewModel = GalNet.Sample.CrossPlatform.ViewModels.SaveSlotsPageViewModel;
using LoadingPageViewModel = GalNet.Sample.CrossPlatform.ViewModels.LoadingPageViewModel;
using GamePageViewModel = GalNet.Sample.CrossPlatform.ViewModels.GamePageViewModel;
using TitlePageViewModel = GalNet.Sample.CrossPlatform.ViewModels.TitlePageViewModel;
using System.Collections.ObjectModel;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using GalNet.Avalonia.GameView.Composition;
using GalNet.Avalonia.GameView.Navigation;
using GalNet.Avalonia.GameView.Page;
using GalNet.Avalonia.GameView.Presentation;
using GalNet.Avalonia.GameView.Services;
using GalNet.Avalonia.GameView.Settings;
using GalNet.Avalonia.GameView.ViewModels;
using GalNet.Avalonia.Themes;
using GalNet.Contracts.Builtins.Gallery;
using GalNet.Core.Execution;
using GalNet.Core.Parameters;
using GalNet.Core.Primitives;
using GalNet.Game.Controls;
using GalNet.Game.Controls.Forms;
using GalNet.Presentation.Abstractions.View;
using Microsoft.Extensions.DependencyInjection;



namespace GeneralTest.Presentation;

[NonParallelizable]
public sealed partial class GameThemeTests
{
    [TestCase("Mono")]
    [TestCase("Ocean")]
    [TestCase("Rose")]
    public async Task ComboBox_popup_focus_selection_and_disabled_states_use_the_player_palette(string paletteName)
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(GeneralTest.Integration.ScreenshotTestApplication).Assembly);
        await session.Dispatch(() =>
        {
            var theme = CreateTheme("Classic", paletteName);
            var combo = new ComboBox { Width = 300, ItemsSource = new[] { "简体中文", "English", "日本語" }, SelectedIndex = 0 };
            var root = new Border { Classes = { "galnet-player" }, Child = combo, Padding = new Thickness(40) };
            root.Styles.Add(theme.CreateStyles());
            var window = new Window { Width = 460, Height = 320, Content = root };
            window.Styles.Add(new global::Avalonia.Themes.Fluent.FluentTheme());
            window.Show();
            try
            {
                window.UpdateLayout();
                var surface = ((ISolidColorBrush)root.FindResource("GalNet.Brush.Surface")!).Color;
                root.Background = (IBrush)root.FindResource("GalNet.Brush.Background")!;
                var text = ((ISolidColorBrush)root.FindResource("GalNet.Brush.TextPrimary")!).Color;
                Assert.That(((ISolidColorBrush)combo.Background!).Color, Is.EqualTo(surface));
                combo.Focus();
                window.UpdateLayout();
                Assert.That(((ISolidColorBrush)combo.Foreground!).Color, Is.EqualTo(text));
                Capture(window, $"ComboBox-{paletteName}-Focused");
                combo.IsDropDownOpen = true;
                window.UpdateLayout();
                var popup = combo.GetVisualDescendants().OfType<Popup>().Single();
                var popupBorder = (Border)popup.Child!;
                Assert.That(((ISolidColorBrush)popupBorder.Background!).Color, Is.EqualTo(surface));
                Assert.That(combo.ContainerFromIndex(0), Is.Not.Null);
                var selected = (ComboBoxItem)combo.ContainerFromIndex(0)!;
                Assert.That(((ISolidColorBrush)selected.Foreground!).Color, Is.EqualTo(text));
                Assert.That(((ISolidColorBrush)selected.FindResource("ComboBoxItemBackgroundSelected")!).Color,
                    Is.EqualTo(((ISolidColorBrush)root.FindResource("GalNet.Brush.Selection")!).Color));
                Capture(window, $"ComboBox-{paletteName}-Open");
                combo.IsDropDownOpen = false;
                combo.IsEnabled = false;
                window.UpdateLayout();
                Assert.That(((ISolidColorBrush)combo.Foreground!).Color,
                    Is.EqualTo(((ISolidColorBrush)root.FindResource("GalNet.Brush.TextDisabled")!).Color));
                Assert.That(((ISolidColorBrush)combo.Background!).Opacity, Is.EqualTo(.18));
                Assert.That(((ISolidColorBrush)combo.BorderBrush!).Opacity, Is.EqualTo(.5));
                var disabledText = combo.GetVisualDescendants().OfType<TextBlock>().First(block => block.Text == "简体中文");
                Assert.That(((ISolidColorBrush)disabledText.Foreground!).Color,
                    Is.EqualTo(((ISolidColorBrush)root.FindResource("GalNet.Brush.TextDisabled")!).Color));
                Capture(window, $"ComboBox-{paletteName}-Disabled");
            }
            finally { window.Close(); }
        }, TestContext.CurrentContext.CancellationToken);
    }

    [Test]
    public async Task Screenshot_previews_cache_each_ui_mode_retry_failures_and_keep_export_separate()
    {
        var calls = new List<bool>();
        var exports = new List<bool>();
        var fail = true;
        var model = new ScreenshotDialogViewModel("directory", "capture.png", includeUi =>
        {
            calls.Add(includeUi);
            if (includeUi && fail) { fail = false; return Task.FromException<byte[]>(new IOException("retry")); }
            return Task.FromResult<byte[]>(includeUi ? [2] : [1]);
        }, (_, _, includeUi) => { exports.Add(includeUi); return Task.FromResult<string?>(null); });
        var first = model.CapturePreviewAsync();
        Assert.That(model.CapturePreviewAsync(), Is.SameAs(first));
        model.IncludeUi = true;
        Assert.ThrowsAsync<IOException>(async () => await model.CapturePreviewAsync());
        Assert.That(await model.CapturePreviewAsync(), Is.EqualTo(new byte[] { 2 }));
        model.IncludeUi = false;
        Assert.That(model.CapturePreviewAsync(), Is.SameAs(first));
        await model.SaveAsync();
        Assert.That(calls, Is.EqualTo(new[] { false, true, true }));
        Assert.That(exports, Is.EqualTo(new[] { false }));
    }

    [Test]
    public async Task Saving_one_slot_preserves_the_other_rows_and_decoded_previews()
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(GeneralTest.Integration.ScreenshotTestApplication).Assembly);
        await session.Dispatch(async () =>
        {
            using var provider = CreateServices(new TemplateAppearance()).BuildServiceProvider();
            using var scope = provider.CreateScope();
            var fake = (TestSession)scope.ServiceProvider.GetRequiredService<IGameSessionService>();
            using var artwork = CreateGalleryArtwork();
            using var stream = new MemoryStream();
            artwork.Save(stream);
            var bytes = stream.ToArray();
            fake.ReplaceSlot(1, fake.SaveSlots[1] with { PreviewImage = bytes });
            var page = scope.ServiceProvider.GetRequiredService<SaveSlotsPageViewModel>();
            while (page.Slots[1].IsPreviewLoading) await Task.Delay(5);
            var rows = page.Slots.ToArray();
            var preview = rows[1].Preview;
            fake.ReplaceSlot(0, new(0, DateTime.UtcNow, "New save", false, false) { PreviewImage = bytes });
            Assert.That(page.Slots[0], Is.Not.SameAs(rows[0]));
            Assert.That(page.Slots[1], Is.SameAs(rows[1]));
            Assert.That(page.Slots[1].Preview, Is.SameAs(preview));
            Assert.That(page.Slots[2], Is.SameAs(rows[2]));
            while (page.Slots[0].IsPreviewLoading) await Task.Delay(5);
            Assert.That(((Bitmap)page.Slots[0].Preview!).PixelSize.Width, Is.EqualTo(480));
        }, TestContext.CurrentContext.CancellationToken);
    }

    [Test]
    public async Task SavePreviewsAreDecodedOnlyForTheCurrentPage()
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(GeneralTest.Integration.ScreenshotTestApplication).Assembly);
        await session.Dispatch(async () =>
        {
            using var provider = CreateServices(new TemplateAppearance()).BuildServiceProvider();
            using var scope = provider.CreateScope();
            var fake = (TestSession)scope.ServiceProvider.GetRequiredService<IGameSessionService>();
            using var artwork = CreateGalleryArtwork();
            using var stream = new MemoryStream();
            artwork.Save(stream);
            var bytes = stream.ToArray();
            for (var index = 0; index < 25; index++)
            {
                var slot = new GameSaveSlot(index, default, "Saved", false, false) { PreviewImage = bytes };
                if (index < 3) fake.ReplaceSlot(index, slot); else fake.AddSlot(slot);
            }
            var page = scope.ServiceProvider.GetRequiredService<SaveSlotsPageViewModel>();
            while (page.Pages.Items.Any(row => row.IsPreviewLoading)) await Task.Delay(5);
            Assert.That(page.Slots.Take(12).All(row => row.Preview is not null), Is.True);
            Assert.That(page.Slots.Skip(12).All(row => row.Preview is null), Is.True);
            page.Pages.CurrentPage = 2;
            while (page.Pages.Items.Any(row => row.IsPreviewLoading)) await Task.Delay(5);
            Assert.That(page.Slots.Take(12).All(row => row.Preview is null), Is.True);
            Assert.That(page.Slots.Skip(12).Take(12).All(row => row.Preview is not null), Is.True);
            Assert.That(page.Slots[24].Preview, Is.Null);
        }, TestContext.CurrentContext.CancellationToken);
    }

    [Test]
    public async Task SaveNameChangesSurvivePageReactivationWithoutReplacingTheEditingRow()
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(GeneralTest.Integration.ScreenshotTestApplication).Assembly);
        await session.Dispatch<bool>(async () =>
        {
            using var provider = CreateServices(new TemplateAppearance()).BuildServiceProvider();
            using var scope = provider.CreateScope();
            var page = scope.ServiceProvider.GetRequiredService<SaveSlotsPageViewModel>();
            await page.ActivateAsync(SaveSlotsMode.Load);
            var row = page.Slots[1];
            await row.RenameCommand.ExecuteAsync("雨中的重逢");
            Assert.That(page.Slots[1], Is.SameAs(row));
            Assert.That(row.Description, Is.EqualTo("雨中的重逢"));
            await page.ActivateAsync(SaveSlotsMode.Load);
            Assert.That(page.Slots[1].Description, Is.EqualTo("雨中的重逢"));
            Assert.That(page.Slots[0].CanRename, Is.False);
            Assert.That(page.Slots[2].CanRename, Is.False);
            return true;
        }, TestContext.CurrentContext.CancellationToken);
    }

    [TestCase(SaveSlotsMode.Load)]
    [TestCase(SaveSlotsMode.Save)]
    public async Task SavePageCreatesOneCardPerSlotWithTheCorrectCommand(SaveSlotsMode mode)
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(GeneralTest.Integration.ScreenshotTestApplication).Assembly);
        await session.Dispatch<bool>(async () =>
        {
            using var provider = CreateServices(new TemplateAppearance()).BuildServiceProvider();
            using var scope = provider.CreateScope();
            var page = scope.ServiceProvider.GetRequiredService<SaveSlotsPageViewModel>();
            await page.ActivateAsync(mode);
            var view = scope.ServiceProvider.GetRequiredService<IPageViewFactory>().Create(page);
            var root = new Border { Child = view };
            root.Classes.Add("galnet-player");
            root.Styles.Add(GalNet.Sample.CrossPlatform.SampleCustomization.CreateStyles());
            var window = new Window { Width = 1280, Height = 720, Content = root };
            window.Show();
            try
            {
                window.UpdateLayout();
                var cards = view.GetVisualDescendants().OfType<SaveSlotCard>().ToArray();
                Assert.That(cards, Has.Length.EqualTo(page.Slots.Count));
                foreach (var card in cards)
                {
                    var row = page.Slots.Single(slot => slot.SlotIndex == card.SlotIndex);
                    Assert.That(card.Command, Is.SameAs(mode == SaveSlotsMode.Save ? row.SaveCommand : row.LoadCommand));
                    Assert.That(card.Command!.CanExecute(null), Is.EqualTo(mode == SaveSlotsMode.Save || !row.IsEmpty && !row.IsCorrupt));
                }
            }
            finally { window.Close(); }
            return true;
        }, TestContext.CurrentContext.CancellationToken);
    }

    [Test]
    public async Task SavePaginationChangesTheRenderedPageAndKeepsItWhenModeChanges()
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(GeneralTest.Integration.ScreenshotTestApplication).Assembly);
        await session.Dispatch<bool>(async () =>
        {
            using var provider = CreateServices(new TemplateAppearance()).BuildServiceProvider();
            using var scope = provider.CreateScope();
            var fake = (TestSession)scope.ServiceProvider.GetRequiredService<IGameSessionService>();
            for (var index = 3; index < 25; index++) fake.AddSlot(new(index, default, "", true, false));
            var page = scope.ServiceProvider.GetRequiredService<SaveSlotsPageViewModel>();
            await page.ActivateAsync(SaveSlotsMode.Load);
            var view = scope.ServiceProvider.GetRequiredService<IPageViewFactory>().Create(page);
            var semi = new Semi.Avalonia.SemiTheme();
            var ursa = new Ursa.Themes.Semi.UrsaSemiTheme();
            Application.Current!.Styles.Add(semi);
            Application.Current.Styles.Add(ursa);
            var root = new Border { Child = view };
            root.Classes.Add("galnet-player");
            root.Styles.Add(GalNet.Sample.CrossPlatform.SampleCustomization.CreateStyles());
            var window = new Window { Width = 1280, Height = 720, Content = root };
            window.Show();
            try
            {
                window.UpdateLayout();
                var pager = view.GetVisualDescendants().OfType<Ursa.Controls.Pagination>().Single();
                Assert.That(pager.IsVisible, Is.True);
                Assert.That(pager.PageCount, Is.EqualTo(3));
                Assert.That(view.GetVisualDescendants().OfType<SaveSlotCard>().Count(), Is.EqualTo(12));
                var next = pager.GetVisualDescendants().OfType<Ursa.Controls.PaginationButton>().Single(button => button.Name == "PART_NextButton");
                Click(window, next);
                window.UpdateLayout();
                Assert.That(page.Pages.CurrentPage, Is.EqualTo(2));
                Assert.That(view.GetVisualDescendants().OfType<SaveSlotCard>().Select(card => card.SlotIndex), Is.EqualTo(Enumerable.Range(12, 12)));
                await page.ActivateAsync(SaveSlotsMode.Save);
                window.UpdateLayout();
                Assert.That(page.Pages.CurrentPage, Is.EqualTo(2));
                Assert.That(pager.CurrentPage, Is.EqualTo(2));
            }
            finally { window.Close(); Application.Current.Styles.Remove(ursa); Application.Current.Styles.Remove(semi); }
            return true;
        }, TestContext.CurrentContext.CancellationToken);
    }

    [Test]
    public async Task SavingWaitsForRenameAndRenameFailureKeepsTheDraftWithoutLoading()
    {
        var finished = new TaskCompletionSource<string>();
        var saves = 0;
        using var row = new GameSaveSlotRowViewModel(new(0, DateTime.Now, "Before", false, false), true,
            _ => { saves++; return Task.CompletedTask; }, _ => Task.CompletedTask, (_, _) => finished.Task);
        var rename = row.RenameCommand.ExecuteAsync("After");
        Assert.That(row.CanRename, Is.False);
        var save = row.SaveCommand.ExecuteAsync(null);
        Assert.That(saves, Is.Zero);
        finished.SetResult("After");
        await Task.WhenAll(rename, save);
        Assert.That(saves, Is.EqualTo(1));
        Assert.That(row.Description, Is.EqualTo("After"));
        using var failed = new GameSaveSlotRowViewModel(new(0, DateTime.Now, "Original", false, false), false,
            _ => Task.CompletedTask, _ => { saves++; return Task.CompletedTask; }, (_, _) => throw new IOException("Unavailable"));
        await failed.RenameCommand.ExecuteAsync("Draft");
        await failed.LoadCommand.ExecuteAsync(null);
        Assert.That(failed.Description, Is.EqualTo("Original"));
        Assert.That(failed.RenameError, Is.Not.Empty);
        Assert.That(saves, Is.EqualTo(1), "A failed metadata edit must not activate the slot.");
    }

    [TestCase("Classic", "Mono")]


    public async Task SaveCardEditsNameWithoutActivatingTheSlotAndHighlightsTheWholePreview(string layout, string palette)
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(GeneralTest.Integration.ScreenshotTestApplication).Assembly);
        await session.Dispatch<bool>(async () =>
        {
            var activations = 0;
            var renamed = "Before";
            using var artwork = CreateGalleryArtwork();
            var card = new SaveSlotCard
            {
                Width = 360,
                Preview = artwork,
                Description = renamed,
                Timestamp = "2026/10/29 18:00",
                CanRename = true,
                Command = new CommunityToolkit.Mvvm.Input.RelayCommand(() => activations++)
            };
            card.RenameCommand = new CommunityToolkit.Mvvm.Input.RelayCommand<string>(name => { renamed = name!; card.Description = name; });
            var root = new StackPanel { Classes = { "galnet-player" }, Margin = new Thickness(36), Spacing = 20 };
            root.Styles.Add(CreateTheme(layout, palette).CreateStyles());
            root.Children.Add(card);
            var other = new Button { Content = "Back" };
            root.Children.Add(other);
            var window = new Window { Width = 640, Height = 420, Content = root };
            window.Show();
            try
            {
                window.UpdateLayout();
                var name = card.GetVisualDescendants().OfType<TextBox>().Single();
                var preview = card.GetVisualDescendants().OfType<Image>().Single();
                Assert.That(preview.Bounds.Height, Is.GreaterThan(200));
                Assert.That(name.BorderThickness, Is.EqualTo(new Thickness(0)));
                Assert.That(name.Focus(), Is.True);
                name.SelectAll();
                window.KeyTextInput("雨中的重逢");
                Assert.That(name.Text, Is.EqualTo("雨中的重逢"));
                window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
                window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
                Assert.That(renamed, Is.EqualTo("雨中的重逢"));
                Assert.That(activations, Is.Zero, "Renaming must not load or overwrite a save.");
                name.Focus();
                name.Text = "discard";
                window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
                window.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
                Assert.That(renamed, Is.EqualTo("雨中的重逢"));
                name.Focus();
                name.Text = "After the rain";
                other.Focus();
                await Task.Yield();
                Assert.That(renamed, Is.EqualTo("After the rain"));
                name.Focus();
                var highlight = card.GetVisualDescendants().OfType<Border>().Single(border => border.Name == "PART_Highlight");
                Assert.That(highlight.Opacity, Is.GreaterThan(0));
                Assert.That(highlight.Bounds.Size, Is.EqualTo(preview.Bounds.Size));
                Capture(window, $"{layout}-{palette}-SaveCard");
                var point = card.TranslatePoint(new Point(180, 50), window)!.Value;
                window.MouseDown(point, MouseButton.Left);
                window.MouseUp(point, MouseButton.Left);
                Assert.That(activations, Is.EqualTo(1));
            }
            finally { window.Close(); }
            return true;
        }, TestContext.CurrentContext.CancellationToken);
    }

    [TestCase("Classic", "Mono")]


    public async Task AudioSettingsKeepSliderAndAccessibleMuteToggleOnOneRow(string layout, string palette)
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(GeneralTest.Integration.ScreenshotTestApplication).Assembly);
        await session.Dispatch<bool>(async () =>
        {
            var muted = false;
            var saves = 0;
            var mute = new BoolSetting("muted", "Mute", false, () => muted, (value, _) => { muted = value; return Task.CompletedTask; });
            var gain = new DoubleSetting("gain", "Master volume", .6, 0, 1, .01, () => .6, (_, _) => Task.CompletedTask)
            { EditorKind = NumericEditorKind.Slider, InlineToggle = mute };
            var flag = new BoolSetting("read", "Read text only", true, () => true, (_, _) => Task.CompletedTask);
            SettingCategory[] categories = [new("audio", "Audio", [gain, mute, flag])];
            new SettingsCoordinator { SaveAsync = _ => { saves++; return Task.CompletedTask; } }.Attach(categories);
            var settings = new GalNet.Avalonia.GameView.Controls.SettingsCategories { Categories = categories, Editors = EditorRegistry.CreateDefault() };
            var root = new Border { Classes = { "galnet-player" }, Padding = new Thickness(32), Child = settings };
            root.Styles.Add(CreateTheme(layout, palette).CreateStyles());
            var window = new Window { Width = 1000, Height = 440, Content = root };
            window.Show();
            try
            {
                window.UpdateLayout();
                var toggle = settings.GetVisualDescendants().OfType<ToggleButton>().Single(control => control.Classes.Contains("player-mute"));
                var slider = settings.GetVisualDescendants().OfType<Slider>().Single();
                var checkbox = settings.GetVisualDescendants().OfType<CheckBox>().Single();
                Capture(window, $"{layout}-{palette}-AudioBeforeToggle");
                Assert.That(checkbox.HorizontalAlignment, Is.EqualTo(global::Avalonia.Layout.HorizontalAlignment.Left));
                Assert.That(BoundsInWindow(toggle, window).Center.Y, Is.EqualTo(BoundsInWindow(slider, window).Center.Y).Within(2));
                Assert.That(BoundsInWindow(toggle, window).Left, Is.GreaterThan(BoundsInWindow(slider, window).Right));
                Click(window, toggle);
                await Task.Delay(80);
                Assert.That(muted, Is.True);
                Assert.That(saves, Is.EqualTo(1));
                Assert.That(toggle.GetVisualDescendants().OfType<global::Avalonia.Controls.Shapes.Path>().Single(path => path.Classes.Contains("mute-slash")).IsVisible, Is.True);
                Capture(window, $"{layout}-{palette}-AudioMuted");
                Click(window, toggle);
                await Task.Delay(80);
                Assert.That(muted, Is.False);
                Capture(window, $"{layout}-{palette}-Audio");
            }
            finally { window.Close(); }
            return true;
        }, TestContext.CurrentContext.CancellationToken);
    }

    [TestCase("Classic")]


    public async Task ShellProvidesEscapeOnSettingsSavesAndGalleryWithoutPageHandlers(string layout)
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(GeneralTest.Integration.ScreenshotTestApplication).Assembly);
        await session.Dispatch<bool>(async () =>
        {
            using var provider = CreateServices(CreateTheme(layout, "Ocean")).BuildServiceProvider();
            using var scope = provider.CreateScope();
            var services = scope.ServiceProvider;
            var navigation = services.GetRequiredService<IGameNavigationService>();
            navigation.ResetTo<TitlePageViewModel>(NavigationTransition.None);
            var shell = services.GetRequiredService<GameShell>();
            var window = new Window { Width = 1920, Height = 1080, Content = shell };
            window.Show();
            try
            {
                PageViewModelBase[] pages = [services.GetRequiredService<SettingsPageViewModel>(),
                    services.GetRequiredService<SaveSlotsPageViewModel>(), services.GetRequiredService<GalleryPageViewModel>()];
                foreach (var page in pages)
                {
                    await navigation.NavigateAsync(page, NavigationTransition.None);
                    window.UpdateLayout();
                    window.Focus();
                    if (page is SettingsPageViewModel)
                    {
                        Assert.That(shell.GetVisualDescendants().OfType<Border>().Any(border => border.Classes.Contains("player-setting-row")), Is.False);
                        Capture(window, $"{layout}-SettingsFields");
                    }
                    window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
                    window.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
                    Assert.That(navigation.CurrentViewModel, Is.TypeOf<TitlePageViewModel>());
                    await Task.Delay(240);
                }
                window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
                window.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
                Assert.That(navigation.CurrentViewModel, Is.TypeOf<TitlePageViewModel>());
            }
            finally { window.Close(); }
            return true;
        }, TestContext.CurrentContext.CancellationToken);
    }

    [TestCase("Classic")]


    public async Task SettingFactoryOverridesKeepOtherEditorsAndSharedRows(string layout)
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(GeneralTest.Integration.ScreenshotTestApplication).Assembly);
        await session.Dispatch(() =>
        {
            string? reason = null;
            var flag = new BoolSetting("flag", "Flag", false, () => false, (_, _) => Task.CompletedTask)
            { EvaluateAvailability = () => new(IsEnabled: reason is null, ReasonKey: reason) };
            var interval = new IntSetting("interval", "Interval", 50, 0, 5000, 10, () => 50, (_, _) => Task.CompletedTask);
            var control = new GalNet.Avalonia.GameView.Controls.SettingsCategories { Editors = EditorRegistry.CreateDefault(), Categories = [new("game", "Game", [flag, interval])] };
            var root = new Border { Classes = { "galnet-player" }, Child = control };
            root.Styles.Add(CreateTheme(layout, "Ocean").CreateStyles());
            var window = new Window { Width = 1280, Height = 720, Content = root };
            window.Show();
            try
            {
                window.UpdateLayout();
                Assert.That(control.GetVisualDescendants().OfType<CheckBox>().Count(), Is.EqualTo(1));
                Assert.That(control.GetVisualDescendants().OfType<Border>().Any(border => border.Classes.Contains("player-setting-row")), Is.False);
                Assert.That(control.GetVisualDescendants().OfType<Control>().All(item => ToolTip.GetTip(item) is null), Is.True,
                    "Settings without a reason must not create empty tooltip containers.");
                reason = "Input.DeviceUnavailable";
                flag.RefreshAvailability();
                window.UpdateLayout();
                Assert.That(control.GetVisualDescendants().OfType<GalNet.Avalonia.GameView.MarkupExtensions.PlayerTextBlock>()
                    .Any(text => text.Key == reason && text.IsVisible), Is.True, "Availability explanations must remain visible inline.");
                var number = control.GetVisualDescendants().OfType<TextBox>().Single();
                Assert.That(number.Focus(NavigationMethod.Tab), Is.True);
                Capture(window, $"{layout}-SettingAffordances");
                var overridden = EditorRegistry.CreateDefault();
                overridden.Replace(ValueEditorIds.Toggle, _ => new FieldEditorLease(new TextBlock { Text = "Overridden boolean editor" }));
                control.Editors = overridden;
                window.UpdateLayout();
                Assert.That(control.GetVisualDescendants().OfType<TextBlock>().Any(text => text.Text == "Overridden boolean editor"), Is.True);
                Assert.That(control.GetVisualDescendants().OfType<CheckBox>(), Is.Empty);
                Assert.That(control.GetVisualDescendants().OfType<TextBox>().Count(), Is.EqualTo(1));
                control.Editors = EditorRegistry.CreateDefault();
                window.UpdateLayout();
                Assert.That(control.GetVisualDescendants().OfType<CheckBox>().Count(), Is.EqualTo(1));
            }
            finally { window.Close(); }
            return true;
        }, TestContext.CurrentContext.CancellationToken);
    }

    [Test]
    public async Task SettingsTabsHideEmptyCategoriesAndKeepSelectionUntilItBecomesHidden()
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(GeneralTest.Integration.ScreenshotTestApplication).Assembly);
        await session.Dispatch(() =>
        {
            var visible = true;
            var item = new BoolSetting("dynamic", "Dynamic", false, () => false, (_, _) => Task.CompletedTask)
            { EvaluateAvailability = () => new(visible) };
            var first = new SettingCategory("first", "First", [new BoolSetting("fixed", "Fixed", false, () => false, (_, _) => Task.CompletedTask)]);
            var second = new SettingCategory("second", "Second", [item]);
            var control = new GalNet.Avalonia.GameView.Controls.SettingsCategories { Categories = [first, second, new("empty", "Empty", [])] };
            var window = new Window { Width = 1280, Height = 720, Content = control };
            window.Show();
            try
            {
                var tabs = control.FindControl<TabControl>("CategoryTabs")!;
                Assert.That(control.VisibleCategories, Is.EqualTo(new[] { first, second }));
                tabs.SelectedItem = second;
                item.RefreshAvailability();
                Assert.That(tabs.SelectedItem, Is.SameAs(second));
                visible = false;
                item.RefreshAvailability();
                Assert.That(control.VisibleCategories, Is.EqualTo(new[] { first }));
                Assert.That(tabs.SelectedItem, Is.SameAs(first));
                visible = true;
                item.RefreshAvailability();
                Assert.That(control.VisibleCategories, Is.EqualTo(new[] { first, second }));
                Assert.That(tabs.SelectedItem, Is.SameAs(first));
            }
            finally { window.Close(); }
            return true;
        }, TestContext.CurrentContext.CancellationToken);
    }

    [Test]
    public async Task SkipPromptDisablesBackgroundAndEscapeClosesWithoutSkipping()
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(GeneralTest.Integration.ScreenshotTestApplication).Assembly);
        await session.Dispatch(async () =>
        {
            var theme = CreateTheme("Classic", "Ocean");
            using var provider = CreateServices(theme).BuildServiceProvider();
            using var scope = provider.CreateScope();
            var services = scope.ServiceProvider;
            var state = services.GetRequiredService<GalNet.Avalonia.GameView.Presentation.GamePresentationState>();
            var controller = new TestPlaybackController();
            state.BindPlayback(controller);
            var navigation = services.GetRequiredService<IGameNavigationService>();
            await navigation.ResetToAsync<GamePageViewModel>(NavigationTransition.None);
            using var shell = services.GetRequiredService<GameShell>();
            var window = new Window { Width = 1280, Height = 720, Content = shell };
            window.Show();
            try
            {
                state.RequestSkipCommand.Execute(null);
                window.UpdateLayout();
                var prompt = shell.FindControl<SkipConfirmation>("SkipPrompt")!;
                Assert.That(prompt.IsVisible, Is.True);
                Assert.That(shell.FindControl<TransitioningContentControl>("PageHost")!.IsEnabled, Is.False);
                Assert.That(prompt.GetVisualDescendants().OfType<Button>().Count(), Is.EqualTo(2));
                window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
                Assert.That(state.IsSkipConfirmationOpen, Is.False);
                Assert.That(controller.Skips, Is.Zero);
                Assert.That(shell.FindControl<TransitioningContentControl>("PageHost")!.IsEnabled, Is.True);
            }
            finally { state.BindPlayback(null); window.Close(); }
            return true;
        }, TestContext.CurrentContext.CancellationToken);
    }

    [Test]
    public async Task PlaybackTogglesPreservePointerSelectionAndSkipRequiresConfirmation([Values("Classic")] string layout, [Values("Ocean", "Rose", "Mono")] string palette)
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(GeneralTest.Integration.ScreenshotTestApplication).Assembly);
        await session.Dispatch(async () =>
        {
            var theme = CreateTheme(layout, palette);
            using var provider = CreateServices(theme).BuildServiceProvider();
            using var scope = provider.CreateScope();
            var state = scope.ServiceProvider.GetRequiredService<GalNet.Avalonia.GameView.Presentation.GamePresentationState>();
            var page = scope.ServiceProvider.GetRequiredService<GamePage>();
            var controller = new TestPlaybackController();
            state.BindPlayback(controller);
            state.IsGameUiReady = true;
            page.DataContext = scope.ServiceProvider.GetRequiredService<GamePageViewModel>();
            var root = new Border { Child = page, Classes = { "galnet-player" } };
            root.Styles.Add(theme.CreateStyles());
            var window = new Window { Width = 1280, Height = 720, Content = root };
            window.Show();
            try
            {
                window.UpdateLayout();
                var quick = page.GetVisualDescendants().OfType<ToggleButton>().Single(button => button.IsEffectivelyVisible && button.Command == state.ToggleQuickCommand);
                var auto = page.GetVisualDescendants().OfType<ToggleButton>().Single(button => button.IsEffectivelyVisible && button.Command == state.ToggleAutoCommand);
                var skip = page.GetVisualDescendants().OfType<Button>().Single(button => button.Command == state.RequestSkipCommand);
                Assert.That(((ISolidColorBrush)quick.Background!).Color.A, Is.Zero);
                Assert.That(((ISolidColorBrush)auto.Background!).Color.A, Is.Zero);
                var quickPoint = BoundsInWindow(quick, window).Center;
                window.MouseMove(quickPoint);
                Assert.That(((ISolidColorBrush)quick.Background!).Color.A, Is.GreaterThan(0), "Hover is indicated by a background fill.");
                var skipPoint = BoundsInWindow(skip, window).Center;
                window.MouseMove(skipPoint);
                var hover = (ISolidColorBrush)skip.Background!;
                Assert.That(hover.Color.A, Is.GreaterThan(0));
                var normalForeground = skip.Foreground;
                window.MouseDown(skipPoint, MouseButton.Left);
                Assert.That(((ISolidColorBrush)skip.Background!).Color, Is.Not.EqualTo(hover.Color));
                Assert.That(skip.Foreground, Is.EqualTo(normalForeground));
                Assert.That(((ISolidColorBrush)skip.GetVisualDescendants().OfType<Border>().Single(item => item.Name == "ToolbarButtonFrame").Background!).Color,
                    Is.EqualTo(((ISolidColorBrush)skip.Background!).Color));
                window.MouseUp(skipPoint, MouseButton.Left);
                state.CancelSkipCommand.Execute(null);
                Click(window, quick);
                Assert.That(state.IsQuickMode, Is.True);
                Assert.That(quick.IsChecked, Is.True);
                window.MouseMove(new Point(1, 1));
                Assert.That(((ISolidColorBrush)quick.Background!).Color.A, Is.GreaterThan(0));
                Assert.That(quick.FontWeight, Is.EqualTo(FontWeight.Normal));
                Click(window, quick);
                Assert.That(state.IsQuickMode, Is.False, "Tunnel cancellation must not turn an off-toggle into an on-toggle.");
                Assert.That(quick.IsChecked, Is.False, "The button must also clear its own toggled visual state.");
                window.MouseMove(new Point(1, 1));
                Assert.That(((ISolidColorBrush)quick.Background!).Color.A, Is.Zero);
                Click(window, quick);
                Click(window, auto);
                Assert.That(state.IsAutoMode, Is.True);
                Assert.That(state.IsQuickMode, Is.False);
                Assert.That(auto.IsChecked, Is.True);
                Click(window, auto);
                Assert.That(state.IsAutoMode, Is.False);
                Assert.That(auto.IsChecked, Is.False);
                Click(window, auto);
                state.ClearPlaybackPointer();
                await state.ToggleAutoCommand.ExecuteAsync(null);
                Assert.That(state.IsAutoMode, Is.False, "Keyboard toggle uses current state rather than a stale pointer snapshot.");
                state.RequestSkipCommand.Execute(null);
                Assert.That(state.IsSkipConfirmationOpen, Is.True);
                Assert.That(controller.Skips, Is.Zero);
                var advances = 0;
                state.AdvanceRequested += () => advances++;
                state.AdvanceCommand.Execute(null);
                Assert.That(advances, Is.Zero);
                state.CancelSkipCommand.Execute(null);
                Assert.That(controller.Skips, Is.Zero);
                state.RequestSkipCommand.Execute(null);
                await state.ConfirmSkipCommand.ExecuteAsync(null);
                Assert.That(controller.Skips, Is.EqualTo(1));
                Assert.That(state.IsSkipConfirmationOpen, Is.False);
                window.MouseDown(new Point(100, 100), MouseButton.Right);
                window.MouseUp(new Point(100, 100), MouseButton.Right);
                Assert.That(advances, Is.Zero);
            }
            finally { state.BindPlayback(null); window.Close(); }
            return true;
        }, TestContext.CurrentContext.CancellationToken);
    }

    private sealed class TestPlaybackController : IPlayerPlaybackController
    {
        public PlaybackMode PlaybackMode { get; private set; }
        public event Action<PlaybackMode>? PlaybackModeChanged;
        public int Skips { get; private set; }
        public void CancelPlayback() { }
        public Task SetPlaybackModeAsync(PlaybackMode mode, CancellationToken cancellationToken = default)
        {
            PlaybackMode = mode;
            PlaybackModeChanged?.Invoke(mode);
            return Task.CompletedTask;
        }
        public Task SkipToUnreadAsync(CancellationToken cancellationToken = default) { Skips++; return Task.CompletedTask; }
        public Task UpdatePlaybackOptionsAsync(PlaybackOptions options, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    [Test]
    public async Task CustomSettingsReleaseEditorsOnReplacementAndDetach()
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(GeneralTest.Integration.ScreenshotTestApplication).Assembly);
        await session.Dispatch(() =>
        {
            var created = 0;
            var released = 0;
            var setting = new CustomSetting<string>("custom", "Custom", "", () => "", (_, _) => Task.CompletedTask,
                _ => { created++; return new FieldEditorLease(new TextBox(), () => released++); });
            var editor = new CustomSettingEditor { DataContext = setting };
            var window = new Window { Content = editor };
            window.Show();
            window.UpdateLayout();
            Assert.That(created, Is.EqualTo(1));
            var original = editor.Content;
            editor.DataContext = null;
            Assert.That(released, Is.EqualTo(1));
            editor.DataContext = setting;
            Assert.That(created, Is.EqualTo(2));
            Assert.That(editor.Content, Is.Not.SameAs(original));
            window.Close();
            Assert.That(released, Is.EqualTo(2));
            return true;
        }, TestContext.CurrentContext.CancellationToken);
    }

    private static readonly string[] GalleryTypeLabels = ["CG", "Video", "Audio"];
    [TestCase("Classic", "Ocean")]
    [TestCase("Classic", "Rose")]
    [TestCase("Classic", "Mono")]






    public async Task Every_layout_palette_combination_renders_and_preserves_game_interaction(string layout, string paletteName)
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(GeneralTest.Integration.ScreenshotTestApplication).Assembly);
        await session.Dispatch(async () =>
        {
            var theme = CreateTheme(layout, paletteName);
            using var provider = CreateServices(theme).BuildServiceProvider();
            using var scope = provider.CreateScope();
            var services = scope.ServiceProvider;
            var factory = services.GetRequiredService<IPageViewFactory>();
            var title = factory.Create(services.GetRequiredService<TitlePageViewModel>());
            var root = new Border { Classes = { "galnet-player" }, Child = title };
            root.Styles.Add(theme.CreateStyles());
            root.TryFindResource("GalNet.Brush.Background", out var rootBackground);
            root.Background = (IBrush?)rootBackground;
            var window = new Window { Width = 1280, Height = 720, Content = root };
            window.Show();
            try
            {
                window.UpdateLayout();
                Assert.That(title.GetVisualDescendants().OfType<Button>().Count(), Is.GreaterThanOrEqualTo(4));
                AssertPalette(root, theme.Palette);
                Capture(window, $"{layout}-{paletteName}-title");
                root.IsEnabled = false;
                window.UpdateLayout();
                var titleText = title.GetVisualDescendants().OfType<TextBlock>()
                    .Single(block => block.Name == "GameTitleText");
                Assert.That(titleText.Text, Is.Not.Empty);
                var titleBrush = (ISolidColorBrush)titleText.Foreground!;
                Assert.That(titleBrush.Color, Is.EqualTo(((ISolidColorBrush)root.FindResource("GalNet.Brush.TextPrimary")!).Color));
                Assert.That(titleBrush.Opacity, Is.EqualTo(1), "A modal scrim must be the only dimming applied to static title text.");
                root.IsEnabled = true;

                var state = services.GetRequiredService<GalNet.Avalonia.GameView.Presentation.GamePresentationState>();
                var page = services.GetRequiredService<GamePage>();
                page.DataContext = scope.ServiceProvider.GetRequiredService<GamePageViewModel>();
                root.Child = page;
                state.IsGameUiReady = true;
                state.IsDialogueVisible = true;
                window.UpdateLayout();
                page.EnsureLayout();
                Assert.That(page.SceneHost.ItemsSource, Is.SameAs(state.Layers));
                Assert.That(page.GetVisualDescendants().Contains(page.Dialogue), Is.True);

                state.TextSpeed = 0;
                using var presenter = new AvaloniaDialoguePresenter(state, page, AvaloniaUiDispatcher.Instance);
                await presenter.StartTypewriter("default_dialogue", "Aster",
                    "A theme changes the layout; the story keeps its state.", TestContext.CurrentContext.CancellationToken);
                Assert.That(page.Dialogue.GetVisualDescendants().OfType<TypewriterTextBlock>().Single().FontSize,
                    Is.EqualTo(layout == "Minimal" ? 20 : 22));
                Assert.That(page.Dialogue.GetVisualDescendants().OfType<TextBlock>().Single(block => block.Text == "Aster").FontSize,
                    Is.EqualTo(layout == "Minimal" ? 24 : 26));
                Capture(window, $"{layout}-{paletteName}-game");

                var advances = 0;
                state.AdvanceRequested += () =>
                {
                    advances++;
                    state.CompleteAdvance();
                };
                var advanceWait = presenter.WaitForClickAsync(TestContext.CurrentContext.CancellationToken);
                Assert.That(advanceWait.IsCompleted, Is.False, "The first dialogue must wait for player input.");
                Click(window, page.Scene);
                await advanceWait.WaitAsync(TimeSpan.FromSeconds(2));
                Assert.That(advances, Is.EqualTo(1));
                advances = 0;
                var hideButton = page.GetVisualDescendants().OfType<Button>().Single(button => ReferenceEquals(button.Command, state.HideUiCommand));
                Click(window, hideButton);
                Assert.That(state.IsUiHidden, Is.True);
                Assert.That(advances, Is.Zero, "Toolbar interaction must not advance the story.");
                state.IsUiHidden = false;

                var choiceWait = presenter.WaitForChoiceAsync("default_choice", ["First option", "Second option"],
                    TestContext.CurrentContext.CancellationToken);
                window.UpdateLayout();
                Assert.That(page.Choice.ItemsSource, Is.SameAs(state.Choices));
                Capture(window, $"{layout}-{paletteName}-choices");
                Click(window, page.Choice.ContainerFromIndex(1)!);
                Assert.That(await choiceWait.WaitAsync(TimeSpan.FromSeconds(2)), Is.EqualTo(1));
                Assert.That(advances, Is.Zero, "Choice input must not also advance the story.");

                state.IsNvlMode = true;
                await presenter.AppendNvlTextAsync("The first remembered line.", TestContext.CurrentContext.CancellationToken);
                await presenter.AppendNvlTextAsync("The second remembered line.", TestContext.CurrentContext.CancellationToken);
                var nvl = page.Nvl;
                root.Child = new TextBlock { Text = "Another page" };
                root.Child = page;
                window.UpdateLayout();
                Assert.That(page.Nvl, Is.SameAs(nvl));
                Assert.That(nvl.GetVisualDescendants().OfType<NvlLinePresenter>().Count(), Is.EqualTo(2));
                Capture(window, $"{layout}-{paletteName}-nvl");

                await presenter.BeginCatchUpAsync();
                presenter.RecordDialogue("Aster", "Skipped\\d{60000}\\skip text is projected without intermediate rendering.");
                presenter.HideDialogue();
                presenter.ShowNvl();
                presenter.ClearNvl();
                presenter.RecordNvlParagraph("Final\\d{60000}\\skip NVL history.");
                Assert.That(nvl.GetVisualDescendants().OfType<NvlLinePresenter>().Count(), Is.EqualTo(2), "Catch-up must not render intermediate clears/appends.");
                await presenter.EndCatchUpAsync(TestContext.CurrentContext.CancellationToken).WaitAsync(TimeSpan.FromSeconds(2));
                window.UpdateLayout();
                Assert.That(page.Dialogue.Text, Is.EqualTo("Skipped\\d{60000}\\skip text is projected without intermediate rendering."));
                Assert.That(state.IsDialogueVisible, Is.False);
                Assert.That(state.IsNvlMode, Is.True);
                Assert.That(nvl.GetVisualDescendants().OfType<NvlLinePresenter>().Single().Text, Is.EqualTo("Final\\d{60000}\\skip NVL history."));

                using var image = new Bitmap(new MemoryStream(page.CaptureScenePng()));
                Assert.That(image.PixelSize.Width, Is.GreaterThan(0));

                root.Child = factory.Create(services.GetRequiredService<SettingsPageViewModel>());
                window.UpdateLayout();
                var settingsTabs = root.Child.GetVisualDescendants().OfType<TabControl>().Single();
                Assert.That(settingsTabs.ItemCount, Is.EqualTo(services.GetRequiredService<IPlayerSettingsService>().Categories.Count(category => category.Items.Any(item => item.IsVisible))));
                Assert.That(root.Child.GetVisualDescendants().OfType<Slider>().Any(slider => slider.IsVisible), Is.True);
                var settingsFrame = root.Child.FindControl<Border>("PageFrame")!;
                var settingsBack = root.Child.FindControl<Button>("PageBackButton")!;
                var frameBounds = BoundsInWindow(settingsFrame, window);
                var backBounds = BoundsInWindow(settingsBack, window);
                Capture(window, $"{layout}-{paletteName}-settings");

                foreach (var viewModelType in new[]
                {
                    typeof(SaveSlotsPageViewModel), typeof(AboutPageViewModel), typeof(LoadingPageViewModel),
                    typeof(GalleryPageViewModel), typeof(CgGalleryPageViewModel), typeof(CgGalleryImagePageViewModel),
                    typeof(AudioGalleryPageViewModel), typeof(VideoGalleryPageViewModel),
                    typeof(VideoGalleryPlayerPageViewModel), typeof(MissingGalleryPageViewModel)
                })
                {
                    var viewModel = (PageViewModelBase)services.GetRequiredService(viewModelType);
                    if (viewModel is GalleryPageViewModel galleryIndex)
                    {
                        foreach (var typeId in GalleryTypeLabels)
                            galleryIndex.Types.Add(new GalleryTypeData(
                                new GalleryTypeRegistration { TypeId = typeId, ResourceTypeId = typeId.ToLowerInvariant() }, []));
                    }
                    if (viewModel is AudioGalleryPageViewModel audioGallery)
                    {
                        audioGallery.State.Items.Add(new GalleryEntryViewModel(new GalleryItemData(
                            new GalleryItem { Id = 1, DisplayNameKey = "melody.name" }, true), "Evening melody / 暮色之声"));
                        audioGallery.State.Items.Add(new GalleryEntryViewModel(new GalleryItemData(
                            new GalleryItem { Id = 2, DisplayNameKey = "locked.name" }, false)));
                    }
                    if (viewModel is GalNet.Sample.CrossPlatform.ViewModels.GalleryGridPageViewModel visualGallery)
                    {
                        visualGallery.Thumbnails.Items.Add(new GalleryEntryViewModel(new GalleryItemData(
                            new GalleryItem { Id = 1, DisplayNameKey = "image.name" }, true), "Evening light / 暮色")
                        { Thumbnail = CreateGalleryArtwork() });
                        visualGallery.Thumbnails.Items.Add(new GalleryEntryViewModel(new GalleryItemData(
                            new GalleryItem { Id = 2, DisplayNameKey = "locked.name" }, false)));
                    }
                    if (viewModel is CgGalleryImagePageViewModel imagePage)
                    {
                        imagePage.State.Title = "Evening light / 暮色";
                        imagePage.State.Image = CreateGalleryArtwork();
                    }
                    root.Child = factory.Create(viewModel);
                    Assert.That(root.Child.GetType().Namespace, Is.EqualTo("GalNet.Sample.CrossPlatform.Views"));
                    window.UpdateLayout();
                    if (root.Child.FindControl<Border>("PageFrame") is { } frame)
                    {
                        var currentFrame = BoundsInWindow(frame, window);
                        Assert.That(currentFrame.Top, Is.EqualTo(frameBounds.Top), viewModelType.Name);
                        Assert.That(currentFrame.Height, Is.EqualTo(frameBounds.Height), viewModelType.Name);
                        Assert.That(currentFrame.Center.X, Is.EqualTo(window.Width / 2).Within(1), "Page content remains centered even when a form has a narrower reading width.");
                        Assert.That(frame.BorderThickness, Is.EqualTo(default(Thickness)), "Pages must not have an enclosing outline.");
                        var currentBack = BoundsInWindow(root.Child.FindControl<Button>("PageBackButton")!, window);
                        Assert.That(currentBack.Top, Is.EqualTo(backBounds.Top));
                        Assert.That(currentBack.Right, Is.EqualTo(currentFrame.Right).Within(1), "Return stays aligned to its page header.");
                    }
                    Capture(window, $"{layout}-{paletteName}-{viewModelType.Name}");
                }

                using var screenshotDialog = (ScreenshotDialog)ActivatorUtilities.CreateInstance(services,
                    services.GetRequiredService<IPageViewRegistry>().GetViewType(typeof(ScreenshotDialogViewModel)));
                root.Child = screenshotDialog;
                window.UpdateLayout();
                Capture(window, $"{layout}-{paletteName}-screenshot-dialog");
            }
            finally { window.Close(); }
            return true;
        }, TestContext.CurrentContext.CancellationToken);
    }

    [TestCase("Classic", 1280, 720)]


    [TestCase("Classic", 800, 500)]


    public async Task Large_gallery_images_keep_the_return_target_visible_and_clickable(string layout, int width, int height)
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(GeneralTest.Integration.ScreenshotTestApplication).Assembly);
        await session.Dispatch(() =>
        {
            var theme = CreateTheme(layout, "Ocean");
            using var provider = CreateServices(theme).BuildServiceProvider();
            using var scope = provider.CreateScope();
            var services = scope.ServiceProvider;
            var navigation = services.GetRequiredService<IGameNavigationService>();
            var state = services.GetRequiredService<CgGalleryImagePageViewModel>();
            state.State.Title = "A very long Gallery image title / 长标题也不能挤占返回按钮";
            state.State.Image = CreateGalleryArtwork();
            navigation.ResetTo<SettingsPageViewModel>(NavigationTransition.None);
            navigation.Navigate<CgGalleryImagePageViewModel>(NavigationTransition.None);
            var page = services.GetRequiredService<IPageViewFactory>().Create(state);
            var root = new Border { Classes = { "galnet-player" }, Child = page };
            root.Styles.Add(theme.CreateStyles());
            var window = new Window { Width = width, Height = height, Content = root };
            window.Show();
            try
            {
                window.UpdateLayout();
                var back = page.FindControl<Button>("PageBackButton")!;
                var media = page.FindControl<Image>("PageMedia")!;
                var backRect = BoundsInWindow(back, window);
                var mediaRect = BoundsInWindow(media, window);
                Assert.That(new Rect(window.ClientSize).Contains(backRect), Is.True);
                Assert.That(new Rect(window.ClientSize).Contains(mediaRect), Is.True);
                Assert.That(mediaRect.Intersects(backRect), Is.False, "The media must not cover the return target.");
                Assert.That(backRect.Width, Is.GreaterThanOrEqualTo(80));
                Assert.That(backRect.Height, Is.GreaterThanOrEqualTo(36));
                Capture(window, $"{layout}-large-image-{width}x{height}");
                Click(window, back);
                Assert.That(navigation.CurrentViewModel, Is.TypeOf<SettingsPageViewModel>());
            }
            finally { window.Close(); }
        }, TestContext.CurrentContext.CancellationToken);
    }

    [Test]
    public void Project_override_is_registered_without_manual_DI_view_registration()
    {
        using var provider = CreateServices(new TemplateAppearance(), views => views.Register<TitlePageViewModel, HostTitle>()).BuildServiceProvider();
        using var scope = provider.CreateScope();
        Assert.That(scope.ServiceProvider.GetRequiredService<IPageViewRegistry>().GetViewType(typeof(TitlePageViewModel)), Is.EqualTo(typeof(HostTitle)));
    }

    [Test]
    public void A_custom_game_page_is_the_same_instance_used_by_the_runtime_and_the_view_factory()
    {
        using var provider = CreateServices(new TemplateAppearance(), views => views.Register<GamePageViewModel, HostGamePage>()).BuildServiceProvider();
        using var scope = provider.CreateScope();
        var services = scope.ServiceProvider;
        var view = services.GetRequiredService<IPageViewFactory>().Create(services.GetRequiredService<GamePageViewModel>());
        Assert.That(view, Is.TypeOf<HostGamePage>());
        Assert.That(services.GetRequiredService<GamePage>(), Is.SameAs(view));
    }

    [Test]
    public void A_game_view_without_the_game_host_contract_is_rejected_during_registration()
    {
        Assert.Throws<InvalidOperationException>(() => CreateServices(new TemplateAppearance(),
            views => views.Register<GamePageViewModel, HostTitle>()));
    }

    [TestCase("Classic")]


    public async Task The_shared_shell_resolves_the_theme_and_navigates_to_theme_owned_pages(string layout)
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(GeneralTest.Integration.ScreenshotTestApplication).Assembly);
        await session.Dispatch(async () =>
        {
            using var provider = CreateServices(CreateTheme(layout, "Ocean")).BuildServiceProvider(
                new ServiceProviderOptions { ValidateScopes = true });
            using var scope = provider.CreateScope();
            var services = scope.ServiceProvider;
            var navigation = services.GetRequiredService<IGameNavigationService>();
            navigation.ResetTo<TitlePageViewModel>();
            var shell = services.GetRequiredService<GameShell>();
            var window = new Window { Width = 1280, Height = 720, Content = shell };
            window.Show();
            try
            {
                window.UpdateLayout();
                var host = shell.FindControl<TransitioningContentControl>("PageHost")!;
                Assert.That(host.Content!.GetType().Namespace, Is.EqualTo("GalNet.Sample.CrossPlatform.Views"));
                Assert.That(shell.Background, Is.Not.Null);
                var title = (Control)host.Content;
                foreach (var transition in new[] { NavigationTransition.None, NavigationTransition.None, NavigationTransition.CrossFade })
                {
                    await navigation.ResetToAsync<TitlePageViewModel>(transition);
                    window.UpdateLayout();
                    Assert.That(window.GetVisualDescendants(), Does.Contain(title),
                        "Repeated background/title navigation must keep the current page visible.");
                }
                await navigation.NavigateAsync(services.GetRequiredService<SettingsPageViewModel>(), NavigationTransition.None);
                window.UpdateLayout();
                Assert.That(host.Content, Is.SameAs(services.GetRequiredService<IPageViewFactory>()
                    .Create(services.GetRequiredService<SettingsPageViewModel>())));
                Assert.That(((Control)host.Content!).FindControl<Button>("PageBackButton"), Is.Not.Null);
            }
            finally { window.Close(); }
        }, TestContext.CurrentContext.CancellationToken);
    }

    [Test]
    public void A_minimal_application_registers_only_its_own_page()
    {
        var services = new ServiceCollection().AddAvaloniaGameView(views => views.Register<TitlePageViewModel, HostTitle>());
        using var provider = services.BuildServiceProvider();
        Assert.That(provider.GetRequiredService<IPageViewRegistry>().GetViewType(typeof(TitlePageViewModel)), Is.EqualTo(typeof(HostTitle)));
    }

    [Test]
    public void A_screenshot_view_without_the_behavior_contract_is_rejected()
    {
        Assert.Throws<InvalidOperationException>(() => CreateServices(new TemplateAppearance(),
            views => views.Register<ScreenshotDialogViewModel, HostTitle>()));
    }

    [TestCase("Classic")]


    public async Task Screenshot_layouts_preserve_preview_save_errors_cancel_and_cleanup(string layout)
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(GeneralTest.Integration.ScreenshotTestApplication).Assembly);
        await session.Dispatch(() =>
        {
            var theme = CreateTheme(layout, "Ocean");
            using var provider = CreateServices(theme).BuildServiceProvider();
            var type = provider.GetRequiredService<IPageViewRegistry>().GetViewType(typeof(ScreenshotDialogViewModel));
            using var dialog = (ScreenshotDialog)ActivatorUtilities.CreateInstance(provider, type);
            dialog.Styles.Add(theme.CreateStyles());
            using var artwork = CreateGalleryArtwork();
            using var stream = new MemoryStream();
            artwork.Save(stream);
            var bytes = stream.ToArray();
            var captureFlags = new List<bool>();
            var saves = new List<(string Directory, string File, bool IncludeUi)>();
            var outcomes = new List<object?>();
            var model = new ScreenshotDialogViewModel("original", "original.png", includeUi =>
            {
                captureFlags.Add(includeUi);
                return Task.FromResult(bytes);
            }, (directory, file, includeUi) =>
            {
                saves.Add((directory, file, includeUi));
                return Task.FromResult<string?>(saves.Count == 1 ? "destination unavailable" : null);
            });
            model.RequestClose += (_, outcome) => outcomes.Add(outcome);
            dialog.DataContext = model;
            var window = new Window { Width = 1000, Height = 850, Content = dialog };
            window.Show();
            try
            {
                window.UpdateLayout();
                var preview = dialog.FindControl<Image>("Preview")!;
                Assert.That(preview.Source, Is.Not.Null);
                Click(window, dialog.FindControl<Button>("CancelButton")!);
                Assert.That(outcomes.Single(), Is.EqualTo(false));
                outcomes.Clear();
                Click(window, dialog.FindControl<CheckBox>("IncludeUiBox")!);
                Assert.That(captureFlags, Has.Count.EqualTo(2));
                Assert.That(captureFlags[0], Is.False);
                Assert.That(captureFlags[1], Is.True);
                dialog.FindControl<TextBox>("DirectoryBox")!.Text = "chosen";
                dialog.FindControl<TextBox>("FileNameBox")!.Text = "chosen.png";
                Click(window, dialog.FindControl<Button>("SaveButton")!);
                Assert.That(saves[0], Is.EqualTo(("chosen", "chosen.png", true)));
                Assert.That(dialog.FindControl<TextBlock>("ErrorBlock")!.Text, Is.EqualTo("destination unavailable"));
                Assert.That(outcomes, Is.Empty);
                model.RequestClose += (_, outcome) => { if (Equals(outcome, true)) dialog.Dispose(); };
                Click(window, dialog.FindControl<Button>("SaveButton")!);
                Assert.That(outcomes.Single(), Is.EqualTo(true));
                Assert.That(preview.Source, Is.Null);
                Click(window, dialog.FindControl<Button>("CancelButton")!);
                Assert.That(outcomes.Count, Is.EqualTo(1));
            }
            finally { window.Close(); }
        }, TestContext.CurrentContext.CancellationToken);
    }

    [Test]
    public async Task A_screenshot_layout_missing_required_controls_fails_clearly()
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(GeneralTest.Integration.ScreenshotTestApplication).Assembly);
        await session.Dispatch(() =>
        {
            var exception = Assert.Throws<InvalidOperationException>(() => new IncompleteScreenshotDialog());
            Assert.That(exception!.Message, Does.Contain("Preview"));
        }, TestContext.CurrentContext.CancellationToken);
    }
    [Test]
    public async Task Missing_game_layout_parts_fail_instead_of_completing_a_blocking_dialogue()
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(GeneralTest.Integration.ScreenshotTestApplication).Assembly);
        await session.Dispatch(() =>
        {
            var page = new GamePage { Template = new FuncControlTemplate<GamePage>((_, _) => new Grid()) };
            Assert.Throws<InvalidOperationException>(() => page.EnsureLayout());
        }, TestContext.CurrentContext.CancellationToken);
    }

    [Test]
    public async Task Player_roots_have_independent_palettes_and_host_resources_win()
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(GeneralTest.Integration.ScreenshotTestApplication).Assembly);
        await session.Dispatch(() =>
        {
            var left = new Border { Classes = { "galnet-player" }, Child = new Button { Content = "Ocean" } };
            var right = new Border { Classes = { "galnet-player" }, Child = new Button { Content = "Mono" } };
            left.Styles.Add(new TemplateAppearance(GamePalette.Ocean).CreateStyles());
            right.Styles.Add(new TemplateAppearance(GamePalette.Mono).CreateStyles());
            var window = new Window { Content = new StackPanel { Children = { left, right } } };
            window.Show();
            try
            {
                window.UpdateLayout();
                left.TryFindResource("GalNet.Brush.Background", out var ocean);
                right.TryFindResource("GalNet.Brush.Background", out var mono);
                Assert.That(((SolidColorBrush)ocean!).Color, Is.Not.EqualTo(((SolidColorBrush)mono!).Color));
                left.Resources["GalNet.Brush.Surface"] = Brushes.Magenta;
                window.UpdateLayout();
                Assert.That(((Button)left.Child!).Background, Is.SameAs(Brushes.Magenta));
                Assert.That(((Button)right.Child!).Background, Is.Not.SameAs(Brushes.Magenta));
            }
            finally { window.Close(); }
        }, TestContext.CurrentContext.CancellationToken);
    }

    [Test]
    public async Task PaletteFactoriesAndUriSourcesProvideIndependentValidResources()
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(GeneralTest.Integration.ScreenshotTestApplication).Assembly);
        await session.Dispatch(() =>
        {
            var original = GamePalette.Mono;
            var factoryPalette = new GamePalette(original.Source, original.CreateResources);
            var uriPalette = new GamePalette(original.Source);
            var first = factoryPalette.CreateResources();
            var second = factoryPalette.CreateResources();
            Assert.That(first, Is.Not.SameAs(second));
            Assert.That(first.TryGetResource("GalNet.Brush.Background", ThemeVariant.Default, out var expected), Is.True);
            Assert.That(uriPalette.CreateResources().TryGetResource("GalNet.Brush.Background", ThemeVariant.Default, out var actual), Is.True);
            Assert.That(((ISolidColorBrush)actual!).Color, Is.EqualTo(((ISolidColorBrush)expected!).Color));
        }, TestContext.CurrentContext.CancellationToken);
    }

    private static void AssertPalette(Control root, GamePalette palette)
    {
        var resources = palette.CreateResources();
        foreach (var name in GamePalette.RequiredBrushes)
        {
            var key = $"GalNet.Brush.{name}";
            Assert.That(root.TryFindResource(key, out var actual), Is.True, key);
            resources.TryGetResource($"GalNet.Palette.{name}Color", ThemeVariant.Default, out var expected);
            Assert.That(((SolidColorBrush)actual!).Color, Is.EqualTo(expected), key);
        }
        Color ColorOf(string name)
        {
            resources.TryGetResource($"GalNet.Palette.{name}Color", ThemeVariant.Default, out var color);
            return (Color)color!;
        }
        foreach (var background in new[] { "Primary", "PrimaryHover", "PrimaryPressed" })
            Assert.That(Contrast(ColorOf("OnPrimary"), ColorOf(background)), Is.GreaterThanOrEqualTo(4.5), background);
        Assert.That(Contrast(ColorOf("TextPrimary"), ColorOf("Surface")), Is.GreaterThanOrEqualTo(4.5));
    }

    private static double Contrast(Color foreground, Color background)
    {
        static double Linear(byte value)
        {
            var channel = value / 255d;
            return channel <= 0.04045 ? channel / 12.92 : Math.Pow((channel + 0.055) / 1.055, 2.4);
        }
        static double Luminance(Color color) => 0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);
        var first = Luminance(foreground);
        var second = Luminance(background);
        return (Math.Max(first, second) + 0.05) / (Math.Min(first, second) + 0.05);
    }

    private static void Capture(Window window, string name)
    {
        window.UpdateLayout();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        using var bitmap = window.CaptureRenderedFrame();
        Assert.That(bitmap, Is.Not.Null);
        var directory = Environment.GetEnvironmentVariable("GALNET_THEME_CAPTURE_DIR");
        if (string.IsNullOrWhiteSpace(directory)) return;
        Directory.CreateDirectory(directory);
        bitmap!.Save(Path.Combine(directory, $"{name}.png"));
    }

    private static void Click(Window window, Control target)
    {
        window.UpdateLayout();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        var point = target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), window)
            ?? throw new InvalidOperationException("The interactive control is not attached to the test window.");
        window.MouseMove(point);
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
    }

    private static Rect BoundsInWindow(Control control, Window window) =>
        new(control.TranslatePoint(default, window)!.Value, control.Bounds.Size);

    private static RenderTargetBitmap CreateGalleryArtwork()
    {
        var bitmap = new RenderTargetBitmap(new PixelSize(3840, 2160));
        using var drawing = bitmap.CreateDrawingContext();
        drawing.DrawRectangle(new SolidColorBrush(Color.Parse("#213C56")), null, new Rect(0, 0, 3840, 2160));
        drawing.DrawEllipse(new SolidColorBrush(Color.Parse("#EDCC9D")), null, new Point(2850, 650), 340, 340);
        drawing.DrawRectangle(new SolidColorBrush(Color.Parse("#3E706C")), null, new Rect(0, 1350, 3840, 810));
        drawing.DrawRectangle(new SolidColorBrush(Color.Parse("#254D53")), null, new Rect(0, 1650, 3840, 510));
        return bitmap;
    }

    private static TemplateAppearance CreateTheme(string layout, string paletteName)
    {
        var palette = paletteName switch { "Ocean" => GamePalette.Ocean, "Rose" => GamePalette.Rose, _ => GamePalette.Mono };
        return new TemplateAppearance(palette);
    }

    private static ServiceCollection CreateServices(TemplateAppearance theme, Action<IPageViewRegistryBuilder>? overrides = null)
    {
        var services = new ServiceCollection();
        GalNet.Sample.CrossPlatform.SampleCustomization.ConfigureServices(services, overrides);
        services.AddScoped<IGameSessionService, TestSession>();
        return services;
    }

    private sealed class ThemeTitle : Control;
    private sealed class IncompleteScreenshotDialog : ScreenshotDialog
    {
        public IncompleteScreenshotDialog() => InitializeDialog();
    }
    private sealed class HostTitle : Control;
    private sealed class HostGamePage : GamePage;

    private sealed class TestSession : IGameSessionService, ISaveSlotNamingSession
    {
        public string GameTitle => "Aster / 星河";
        public string StatusMessage => "A visual novel built with GalNet";
        public bool IsReady => true;
        public bool IsPlaying => false;
        public bool CanContinue => true;
        private readonly ObservableCollection<GameSaveSlot> _slots = new()
        {
            new(0, default, "", true, false),
            new(1, new DateTime(2026, 10, 11, 12, 0, 0, DateTimeKind.Utc), "Chapter one / 第一章", false, false),
            new(2, default, "Unavailable save", false, true)
        };
        public ReadOnlyObservableCollection<GameSaveSlot> SaveSlots { get; }
        public TestSession() => SaveSlots = new(_slots);
        public void AddSlot(GameSaveSlot slot) => _slots.Add(slot);
        public void ReplaceSlot(int index, GameSaveSlot slot) => _slots[index] = slot;
        public event PropertyChangedEventHandler? PropertyChanged { add { } remove { } }
        public Task StartNewGameAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task ContinueAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task StopAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task SaveAsync(int slotIndex, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task LoadAsync(int slotIndex, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public bool CanRenameSlots => true;
        public Task<string> RenameSlotAsync(int slotIndex, string name, CancellationToken cancellationToken = default)
        {
            _slots[slotIndex] = _slots[slotIndex] with { Description = name };
            return Task.FromResult(name);
        }
    }
}
