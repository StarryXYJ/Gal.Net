using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.VisualTree;
using GalNet.Contracts.Builtins;
using GalNet.Contracts.Builtins.Scene;
using GalNet.Core.Parameters;
using GalNet.Editor.Abstraction.Services;
using GalNet.Editor.Controls;
using GalNet.Editor.Dock;
using GalNet.Editor.History;
using GalNet.Editor.Models.Graph;
using GalNet.Editor.Services;
using GalNet.Editor.ViewModels;
using GalNet.Game.Controls.Forms;
using Microsoft.Extensions.DependencyInjection;

namespace GeneralTest.Editor;

public sealed partial class ProjectWorkspaceLifecycleTests
{
    [Test]
    public async Task SteamAchievementSelectorUsesDeclaredIdsInTheMountedInspector()
    {
        await using var ui = HeadlessUnitTestSession.StartNew(typeof(EditorFormTestApplication));
        await ui.Dispatch<bool>(async () =>
        {
            PrepareGroupTheme(); using var services = Services();
            var projects = services.GetRequiredService<IProjectService>();
            var configuration = new DefaultProjectOptions().ToConfiguration();
            configuration.Set(SteamProjectOptions.Section, new() { AppId = 12345, Enabled = true, Achievements = ["FIRST", "SECOND"] });
            var project = await projects.CreateAsync(Path.Combine(_root, "SteamAchievement"), "Steam", configuration, Path.Combine(AppContext.BaseDirectory, "DefaultContracts"));
            var workspace = project.Services.GetRequiredService<EditorWorkspaceViewModel>();
            var group = workspace.Nodes.Single(node => node.NodeKind == GraphNodeKind.LinearGroup);
            var entry = workspace.InsertEntriesInto(group, 0, 1, BuiltinEntryIds.UnlockAchievement).Single();
            using var page = ActivatorUtilities.CreateInstance<GroupEditorPanelViewModel>(project.Services, group.Id);
            var inspector = new DtoEditorHost { Item = entry.DetailForm!.Item, Registry = page.FieldEditors };
            inspector.Styles.Add(new StyleInclude(new Uri("avares://GalNet.Editor/")) { Source = new Uri("avares://GalNet.Editor/Controls/AuthorFormStyles.axaml") });
            var window = new Window { Content = inspector, Width = 800, Height = 900 }; window.Show(); TimelinePump(window);
            try
            {
                var input = inspector.GetVisualDescendants().OfType<ComboBox>().Single(control => control.Name == "SteamAchievementInput");
                Assert.That(input.Items.Cast<object>().Select(item => item.ToString()), Does.Contain("SECOND"));
                input.SelectedItem = input.Items.Cast<object>().Single(item => item.ToString() == "SECOND");
                TimelinePump(window);
                Assert.That(entry.Source.Parameters["id"].GetString(), Is.EqualTo("SECOND"));
                var settings = project.Services.GetRequiredService<ProjectSettingsPanelViewModel>();
                var steamSection = settings.Sections.Single(section => section.Id == SteamProjectOptions.Section.Id);
                var achievements = steamSection.Item.Fields.Single(field => field.Id == "achievements");
                await steamSection.Binding(achievements).CommitAsync(new(JsonSerializer.SerializeToElement(new[] { "FIRST" })), CancellationToken.None);
                await settings.CommitDraftAsync();
                TimelinePump(window);
                Assert.That(entry.Source.Parameters["id"].GetString(), Is.EqualTo("SECOND"));
                Assert.That(input.SelectedItem, Is.EqualTo("SECOND"));
                var problems = project.Services.GetRequiredService<ProblemsPanelViewModel>();
                problems.ValidateCommand.Execute(null);
                Assert.That(problems.Problems.Any(problem => problem.Code == "steam.achievementUnknown"
                    && problem.Target?.EntryId == entry.StableId && problem.Target.FieldId == "id"), Is.True);
            }
            finally { window.Close(); page.Dispose(); await projects.CloseAsync(); }
            return true;
        }, CancellationToken.None);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task AudioTrackComboboxIsMountedInTheActualGroupPageAndInspector(bool common)
    {
        await using var ui = HeadlessUnitTestSession.StartNew(typeof(EditorFormTestApplication));
        await ui.Dispatch<bool>(async () =>
        {
            PrepareGroupTheme(); using var services = Services(); var projects = services.GetRequiredService<IProjectService>();
            var project = await projects.CreateAsync(Path.Combine(_root, "GroupTrackInput"), "Tracks", new DefaultProjectOptions { AudioTracks = BuiltinAudioDefaults.Create().Tracks.ToList(), AudioBuses = BuiltinAudioDefaults.Create().Buses.ToList() }.ToConfiguration(), Path.Combine(AppContext.BaseDirectory, "DefaultContracts"));
            var workspace = project.Services.GetRequiredService<EditorWorkspaceViewModel>();
            var group = workspace.Nodes.Single(node => node.NodeKind == GraphNodeKind.LinearGroup);
            var entry = workspace.InsertEntriesInto(group, 0, 1, BuiltinEntryIds.PlayAudio).Single();
            using var page = ActivatorUtilities.CreateInstance<GroupEditorPanelViewModel>(project.Services, group.Id); entry.IsParametersExpanded = true;
            var view = new EntryListEditorControl { DataContext = page, UseCommonFields = common };
            var inspector = new DtoEditorHost { Item = entry.DetailForm!.Item, Registry = page.FieldEditors };
            inspector.Styles.Add(new StyleInclude(new Uri("avares://GalNet.Editor/")) { Source = new Uri("avares://GalNet.Editor/Controls/AuthorFormStyles.axaml") });
            var panel = new StackPanel { Children = { view, inspector } };
            var window = new Window { Content = panel, Width = 1000, Height = 1000 }; window.Show(); TimelinePump(window);
            try
            {
                var input = view.GetVisualDescendants().OfType<ComboBox>().Single(control => control.Name == "AudioTrackInput");
                Assert.That(input.IsEffectivelyVisible, Is.True);
                Assert.That(inspector.GetVisualDescendants().OfType<ComboBox>().Single(control => control.Name == "AudioTrackInput").IsEffectivelyVisible, Is.True);
                input.SelectedItem = input.Items.Cast<object>().Single(item => item.ToString()!.EndsWith("(sfx)", StringComparison.Ordinal));
                TimelinePump(window);
                Assert.That(entry.Source.Parameters["trackId"].GetString(), Is.EqualTo("sfx"));
                await project.Services.GetRequiredService<EditorHistories>().Content.UndoAsync();
                Assert.That(entry.Source.Parameters.GetValueOrDefault("trackId").ValueKind is JsonValueKind.Undefined || entry.Source.Parameters["trackId"].GetString() == "bgm", Is.True);
            }
            finally { window.Close(); page.Dispose(); await projects.CloseAsync(); }
            return true;
        }, CancellationToken.None);
    }

    [Test]
    public async Task AudioBusEffectTargetUsesBusDeclarationsInTheMountedInspector()
    {
        await using var ui = HeadlessUnitTestSession.StartNew(typeof(EditorFormTestApplication));
        await ui.Dispatch<bool>(async () =>
        {
            PrepareGroupTheme(); using var services = Services(); var projects = services.GetRequiredService<IProjectService>();
            var defaults = BuiltinAudioDefaults.Create();
            var project = await projects.CreateAsync(Path.Combine(_root, "BusEffectInput"), "Audio", new DefaultProjectOptions
            {
                AudioTracks = defaults.Tracks.ToList(),
                AudioBuses = [.. defaults.Buses, new() { Id = "room", Name = "Room" }]
            }.ToConfiguration(), Path.Combine(AppContext.BaseDirectory, "DefaultContracts"));
            var workspace = project.Services.GetRequiredService<EditorWorkspaceViewModel>();
            var group = workspace.Nodes.Single(node => node.NodeKind == GraphNodeKind.LinearGroup);
            var entry = workspace.InsertEntriesInto(group, 0, 1, BuiltinEntryIds.ApplyAudioSEffect).Single();
            using var page = ActivatorUtilities.CreateInstance<GroupEditorPanelViewModel>(project.Services, group.Id);
            var scope = entry.DetailForm!.Fields.Single(field => field.Id == "scope");
            await entry.DetailForm.Binding(scope).CommitAsync(new(JsonSerializer.SerializeToElement("bus")), default);
            var inspector = new DtoEditorHost { Item = entry.DetailForm.Item, Registry = page.FieldEditors };
            inspector.Styles.Add(new StyleInclude(new Uri("avares://GalNet.Editor/")) { Source = new Uri("avares://GalNet.Editor/Controls/AuthorFormStyles.axaml") });
            var window = new Window { Content = inspector, Width = 800, Height = 900 }; window.Show(); TimelinePump(window);
            try
            {
                var input = inspector.GetVisualDescendants().OfType<ComboBox>().Single(control => control.Name == "AudioTrackInput");
                input.SelectedItem = input.Items.Cast<object>().Single(item => item.ToString() == "Room (room)");
                TimelinePump(window);
                Assert.That(entry.Source.Parameters["targetId"].GetString(), Is.EqualTo("room"));
                Assert.That(entry.Source.Parameters["scope"].GetString(), Is.EqualTo("bus"));
            }
            finally { window.Close(); page.Dispose(); await projects.CloseAsync(); }
            return true;
        }, CancellationToken.None);
    }

    [Test]
    public async Task FlipbookInputsPatchSingleMembersPreserveDraftsAndRejectInvalidGrid()
    {
        await using var ui = HeadlessUnitTestSession.StartNew(typeof(EditorFormTestApplication));
        await ui.Dispatch<bool>(async () =>
        {
            PrepareGroupTheme();
            var registry = EditorFieldEditors.CreateDefault();
            var binding = new PropertyBinding("{\"Columns\":4,\"rows\":2,\"frameCount\":8,\"index\":0,\"opaque\":9007199254740993}");
            var field = LayerShowOptions.Schema.Single(item => item.Id == "flipbook");
            using var context = new FieldEditorContext(field, binding, registry);
            using var lease = registry.Resolve(field, typeof(LayerShowOptions))(context);
            var window = new Window { Content = lease.Control, Width = 700, Height = 500 }; window.Show(); TimelinePump(window);
            try
            {
                TextBox Input(string name) => NumericControlTestSupport.NamedInputs(lease.Control, "Flipbook" + name).Single();
                Assert.That(binding.Commits, Is.Zero);
                Assert.That(Input("Columns").Text, Is.EqualTo("4"));
                Input("Index").Text = "2.5"; PressGroupKey(Input("Index"), Key.Enter); TimelinePump(window);
                Assert.That(binding.Commits, Is.EqualTo(1));
                Assert.That(binding.Value.Json!.Value.GetProperty("index").GetSingle(), Is.EqualTo(2.5f));
                Assert.That(binding.Value.Json.Value.GetProperty("Columns").GetInt32(), Is.EqualTo(4));
                Assert.That(binding.Value.Json.Value.GetProperty("opaque").GetRawText(), Is.EqualTo("9007199254740993"));
                Input("FrameCount").Text = "9"; PressGroupKey(Input("FrameCount"), Key.Enter); TimelinePump(window);
                Assert.That(binding.Commits, Is.EqualTo(1));
                Assert.That(Input("FrameCount").Text, Is.EqualTo("9"), "Rejected input remains editable.");
                PressGroupKey(Input("FrameCount"), Key.Escape);
                Assert.That(Input("FrameCount").Text, Is.EqualTo("8"));
                Input("Rows").Text = "-";
                Input("Index").Text = "3"; PressGroupKey(Input("Index"), Key.Enter); TimelinePump(window);
                Assert.That(Input("Rows").Text, Is.EqualTo("-"), "A sibling edit retains the local draft.");
                Input("Columns").Text = "0"; PressGroupKey(Input("Columns"), Key.Enter); TimelinePump(window);
                Assert.That(binding.Commits, Is.EqualTo(2));
                Assert.That(binding.Value.Json.Value.GetProperty("Columns").GetInt32(), Is.EqualTo(4));
            }
            finally { window.Close(); }
            return true;
        }, CancellationToken.None);
    }

    [Test]
    public async Task AudioTrackComboboxesUseProjectTracksAndPreserveUnknownIdsWithoutInitialWrites()
    {
        await using var ui = HeadlessUnitTestSession.StartNew(typeof(EditorFormTestApplication));
        await ui.Dispatch<bool>(async () =>
        {
            PrepareGroupTheme(); using var services = Services(); var projects = services.GetRequiredService<IProjectService>();
            var tracks = BuiltinAudioDefaults.Create().Tracks.ToList();
            tracks.Add(new() { Id = "ambience", Name = "Ambience", BusId = "sfx" });
            var project = await projects.CreateAsync(Path.Combine(_root, "TrackInputs"), "Tracks", new DefaultProjectOptions { AudioTracks = tracks, AudioBuses = BuiltinAudioDefaults.Create().Buses.ToList() }.ToConfiguration(), Path.Combine(AppContext.BaseDirectory, "DefaultContracts"));
            try
            {
                var registry = project.Services.GetRequiredService<EditorRegistry>();
                var tables = new (Type Type, FieldDescriptor Field)[]
                {
                    (typeof(AudioTrackOptions), AudioTrackOptions.Schema.Single(field => field.Id == "trackId")),
                    (typeof(AudioStopOptions), AudioStopOptions.Schema.Single(field => field.Id == "trackId")),
                    (typeof(AudioPlayOptions), AudioPlayOptions.Schema.Single(field => field.Id == "trackId")),
                    (typeof(AudioSEffectOptions), AudioSEffectOptions.Schema.Single(field => field.Id == "targetId")),
                    (typeof(AudioSEffectStopOptions), AudioSEffectStopOptions.Schema.Single(field => field.Id == "targetId")),
                    (typeof(TextVoiceOptions), TextVoiceOptions.Schema.Single(field => field.Id == "trackId")),
                    (typeof(NvlVoiceOptions), NvlVoiceOptions.Schema.Single(field => field.Id == "trackId"))
                };
                foreach (var (type, field) in tables)
                {
                    var binding = new PropertyBinding("\"legacy\"");
                    using var context = new FieldEditorContext(field, binding, registry);
                    using var lease = registry.Resolve(field, type)(context);
                    var input = (ComboBox)lease.Control;
                    Assert.That(input.Name, Is.EqualTo("AudioTrackInput"));
                    Assert.That(input.SelectedItem!.ToString(), Is.EqualTo("legacy"));
                    Assert.That(binding.Commits, Is.Zero);
                    input.SelectedItem = input.Items.Cast<object>().Single(item => item.ToString() == "Ambience (ambience)");
                    Assert.That(binding.Commits, Is.EqualTo(1));
                    Assert.That(binding.Value.Json!.Value.GetString(), Is.EqualTo("ambience"));
                    Assert.That(input.Items.Cast<object>().Any(item => item.ToString() == "legacy"), Is.False);
                    var options = project.Configuration.ReadDefaultOptions();
                    var index = options.AudioTracks.FindIndex(track => track.Id == "ambience");
                    options.AudioTracks[index] = options.AudioTracks[index] with { Name = "Atmosphere" };
                    project.Configuration.Set(DefaultProjectConfiguration.Section, options);
                    project.Services.GetRequiredService<IProjectContentSession>().Refresh();
                    Assert.That(input.SelectedItem!.ToString(), Is.EqualTo("Atmosphere (ambience)"));
                    Assert.That(binding.Commits, Is.EqualTo(1), "Refreshing project settings must not write the entry.");
                    options.AudioTracks[index] = options.AudioTracks[index] with { Name = "Ambience" };
                    project.Configuration.Set(DefaultProjectConfiguration.Section, options);
                    project.Services.GetRequiredService<IProjectContentSession>().Refresh();
                }
            }
            finally { await projects.CloseAsync(); }
            return true;
        }, CancellationToken.None);
    }

    [Test]
    public async Task GroupTransformAndColorUseRealControlsSingleHistoryAndLosslessSave()
    {
        var ui = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(EditorFormTestApplication).Assembly);
        await ui.Dispatch<bool>(async () =>
        {
            PrepareGroupTheme(); Application.Current!.Styles.Add(new Semi.Avalonia.ColorPicker.ColorPickerSemiTheme());
            using var services = Services(); var projects = services.GetRequiredService<IProjectService>();
            var project = await projects.CreateAsync(Path.Combine(_root, "PropertyEditors"), "Properties", new(), Path.Combine(AppContext.BaseDirectory, "DefaultContracts"));
            var workspace = project.Services.GetRequiredService<EditorWorkspaceViewModel>(); var group = workspace.Nodes.Single(node => node.NodeKind == GraphNodeKind.LinearGroup);
            var entry = workspace.InsertEntriesInto(group, 0, 1, BuiltinEntryIds.ShowColorLayer).Single();
            entry.Source.Parameters["transform"] = JsonSerializer.Deserialize<JsonElement>("{\"x\":2,\"opaque\":{\"n\":9007199254740993}}");
            entry.Source.Parameters["color"] = JsonSerializer.SerializeToElement("#80112233");
            using var page = ActivatorUtilities.CreateInstance<GroupEditorPanelViewModel>(project.Services, group.Id); entry.IsParametersExpanded = true;
            var view = new EntryListEditorControl { DataContext = page }; var window = new Window { Content = view, Width = 1000, Height = 760 }; window.Show(); TimelinePump(window);
            try
            {
                var history = project.Services.GetRequiredService<EditorHistories>().Content; history.Clear();
                var transform = view.GetVisualDescendants().OfType<Grid>().Single(item => item.Name == "TransformEditor");
                Assert.That(transform.GetVisualDescendants().OfType<Button>().Single(item => item.Name == "RepairProperty").IsEffectivelyVisible, Is.False);
                var x = NumericControlTestSupport.NamedInputs(transform, "TransformX").Single();
                var scale = NumericControlTestSupport.NamedInputs(transform, "TransformScaleX").Single();
                Assert.That(x.TranslatePoint(default, transform)!.Value.X, Is.EqualTo(scale.TranslatePoint(default, transform)!.Value.X));
                Assert.That(scale.Text, Is.EqualTo("1")); Assert.That(history.CanUndo, Is.False);
                scale.Text = "1.25";
                var z = view.GetVisualDescendants().OfType<SchemaForm>().SelectMany(item => item.Contexts).Single(item => item.Field.Id == "z");
                Assert.That(await z.CommitValueAsync(1001f), Is.True); Assert.That(scale.Text, Is.EqualTo("1.25"), "An unrelated field update must preserve the transform draft.");
                PressGroupKey(scale, Key.Escape); await history.UndoAsync(); history.Clear();
                var row = view.GetVisualDescendants().OfType<FieldEditorRow>().Single(item => item.Context?.Field.Id == "transform");
                var label = row.GetVisualDescendants().OfType<ContentControl>().Single(item => item.Name == "FieldLabel");
                var reset = row.GetVisualDescendants().OfType<Button>().Single(item => item.Name == "UseDefault");
                Assert.That(label.TranslatePoint(default, row)!.Value.Y, Is.LessThan(15));
                Assert.That(reset.TranslatePoint(default, row)!.Value.Y, Is.LessThan(15));
                Assert.That(reset.TranslatePoint(default, row)!.Value.X, Is.GreaterThan(transform.TranslatePoint(default, row)!.Value.X + transform.Bounds.Width - 1));
                Assert.That(view.GetVisualDescendants().OfType<Button>().Where(item => item.IsEffectivelyVisible).Any(item => item.Name is "SetNull" or "OmitField" or "RevertDraft"), Is.False);
                x.Text = "-20"; PressGroupKey(x, Key.Enter); TimelinePump(window);
                Assert.That(entry.Source.Parameters["transform"].GetProperty("x").GetSingle(), Is.EqualTo(-20));
                Assert.That(entry.Source.Parameters["transform"].TryGetProperty("X", out _), Is.False);
                Assert.That(entry.Source.Parameters["transform"].GetProperty("opaque").GetProperty("n").GetRawText(), Is.EqualTo("9007199254740993"));
                await history.UndoAsync(); Assert.That(history.CanUndo, Is.False); Assert.That(entry.Source.Parameters["transform"].GetProperty("x").GetSingle(), Is.EqualTo(2));
                await history.RedoAsync();
                x.Text = ""; PressGroupKey(x, Key.Enter); TimelinePump(window);
                Assert.That(entry.Source.Parameters["transform"].TryGetProperty("x", out _), Is.False);
                Assert.That(x.Text, Is.EqualTo("0")); await history.UndoAsync();
                Assert.That(entry.Source.Parameters["transform"].GetProperty("x").GetSingle(), Is.EqualTo(-20)); history.Clear();
                var pick = view.GetVisualDescendants().OfType<Button>().Single(item => item.Name == "PickColor");
                Click(window, pick); TimelinePump(window);
                var popup = (StackPanel)((Flyout)pick.Flyout!).Content!;
                var picker = popup.GetVisualDescendants().OfType<ColorView>().Single();
                Assert.That(picker.GetVisualDescendants().OfType<ColorSpectrum>().Any(), Is.True, "The themed color spectrum must actually exist.");
                picker.Color = Color.Parse("#40203040"); Assert.That(history.CanUndo, Is.False);
                popup.GetVisualDescendants().OfType<Button>().Single(item => item.Name == "CancelColor").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.That(entry.Source.Parameters["color"].GetString(), Is.EqualTo("#80112233"));
                Click(window, pick); TimelinePump(window); picker.Color = Color.Parse("#40203040");
                popup.GetVisualDescendants().OfType<Button>().Single(item => item.Name == "ApplyColor").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); TimelinePump(window);
                Assert.That(entry.Source.Parameters["color"].GetString(), Is.EqualTo("#40203040"));
                await history.UndoAsync(); Assert.That(history.CanUndo, Is.False); Assert.That(entry.Source.Parameters["color"].GetString(), Is.EqualTo("#80112233"));
                await history.RedoAsync();
                var hex = view.GetVisualDescendants().OfType<TextBox>().Single(item => item.Name == "ColorHex");
                hex.Text = "#invalid"; PressGroupKey(hex, Key.Enter);
                Assert.That(entry.Source.Parameters["color"].GetString(), Is.EqualTo("#40203040"));
                PressGroupKey(hex, Key.Escape); Assert.That(hex.Text, Is.EqualTo("#40203040"));
                var locale = project.Services.GetRequiredService<IEditorLocalizationService>();
                foreach (var language in new[] { "en-US", "ja-JP", "ko-KR", "zh-CN" })
                {
                    locale.ApplyLocale(language); TimelinePump(window);
                    Assert.That(view.GetVisualDescendants().OfType<FieldEditorActions>().First().DefaultText, Is.EqualTo(locale["Form.Reset"]));
                    Assert.That(transform.GetVisualDescendants().OfType<TextBlock>().Any(item => item.Text == locale["Form.Transform.ScaleX"]), Is.True);
                }
                CapturePropertyFrame(window, "group-properties-wide.png");
                window.Width = 520; TimelinePump(window);
                Assert.That(row.Bounds.Width, Is.LessThan(480));
                Assert.That(transform.TranslatePoint(default, row)!.Value.Y, Is.GreaterThan(label.Bounds.Height));
                CapturePropertyFrame(window, "group-properties-narrow.png");
                await workspace.SaveAsync(); var path = project.RootPath; var groupId = group.Id; var id = entry.StableId;
                window.Close(); page.Dispose(); await projects.CloseAsync(); project = await projects.OpenAsync(path);
                var reopened = project.Services.GetRequiredService<EditorGroupProjectionStore>().Get(groupId).Entries.Single(item => item.StableId == id);
                Assert.That(reopened.Source.Parameters["color"].GetString(), Is.EqualTo("#40203040"));
                Assert.That(reopened.Source.Parameters["transform"].GetProperty("x").GetSingle(), Is.EqualTo(-20));
                Assert.That(reopened.Source.Parameters["transform"].GetProperty("opaque").GetProperty("n").GetRawText(), Is.EqualTo("9007199254740993"));
            }
            finally { window.Close(); page.Dispose(); if (projects.Current is not null) await projects.CloseAsync(); }
            return true;
        }, CancellationToken.None);
    }

    [Test]
    public async Task TimelinePropertyOpensItsOwnEntryAndReopensDockWithoutCreatingMissingData()
    {
        var ui = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(EditorFormTestApplication).Assembly);
        await ui.Dispatch<bool>(async () =>
        {
            PrepareGroupTheme(); using var services = Services(); var projects = services.GetRequiredService<IProjectService>();
            var project = await projects.CreateAsync(Path.Combine(_root, "TimelineProperty"), "Timeline", new(), Path.Combine(AppContext.BaseDirectory, "DefaultContracts"));
            var workspace = project.Services.GetRequiredService<EditorWorkspaceViewModel>(); var group = workspace.Nodes.Single(node => node.NodeKind == GraphNodeKind.LinearGroup);
            var entry = workspace.InsertEntriesInto(group, 0, 1, BuiltinEntryIds.PlayTimeline).Single(); entry.Source.Parameters.Remove("timeline");
            var other = workspace.InsertEntriesInto(group, 1, 1, BuiltinEntryIds.Wait).Single();
            var factory = project.Services.GetRequiredService<EditorDockFactory>(); var layout = factory.CreateLayout(); factory.InitLayout(layout); factory.OpenGroupEditor(group);
            var page = TimelineDockables(layout).Select(item => item.Context).OfType<GroupEditorPanelViewModel>().Single(); entry.IsParametersExpanded = true;
            var view = new EntryListEditorControl { DataContext = page }; var window = new Window { Content = view, Width = 1000, Height = 750 }; window.Show(); TimelinePump(window);
            try
            {
                page.SelectedEntry = other; var history = project.Services.GetRequiredService<EditorHistories>().Content; history.Clear();
                var open = view.GetVisualDescendants().OfType<Button>().Single(item => item.Name == "OpenTimeline");
                var timelineRow = view.GetVisualDescendants().OfType<FieldEditorRow>().Single(item => item.Context?.Field.Id == "timeline");
                Assert.That(timelineRow.GetVisualDescendants().OfType<Button>().Single(item => item.Name == "UseDefault").IsEnabled, Is.False);
                Assert.That(await timelineRow.Context!.ResetAsync(), Is.False);
                factory.ToggleGlobalPanel(EditorDockPanelIds.Timeline);
                Click(window, open); TimelinePump(window);
                Assert.That(page.SelectedEntry, Is.SameAs(entry));
                Assert.That(project.Services.GetRequiredService<EntrySelectionContext>().Current?.EntryId, Is.EqualTo(entry.StableId));
                Assert.That(TimelineDockables(layout).Count(item => item.Id == EditorDockPanelIds.Timeline), Is.EqualTo(1));
                Assert.That(project.Services.GetRequiredService<TimelineEditSession>().CanCreate, Is.True);
                Assert.That(entry.Source.Parameters.ContainsKey("timeline"), Is.False); Assert.That(history.CanUndo, Is.False);
                page.DeleteEntries([entry.StableId]); open.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.That(project.Services.GetRequiredService<EntrySelectionContext>().Current?.EntryId, Is.Not.EqualTo(entry.StableId));
            }
            finally { window.Close(); await projects.CloseAsync(); }
            return true;
        }, CancellationToken.None);
    }

    private static void CapturePropertyFrame(Window window, string name)
    {
        if (Environment.GetEnvironmentVariable("GALNET_EDITOR_TEST_ARTIFACTS") is not { Length: > 0 } path) return;
        using var frame = window.CaptureRenderedFrame(); frame!.Save(Path.Combine(path, name));
    }

    [Test]
    public async Task CompactInputsDistinguishEmptyStringAbsentNullDefaultAndMissingRequired()
    {
        var ui = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(EditorFormTestApplication).Assembly);
        await ui.Dispatch<bool>(async () =>
        {
            PrepareGroupTheme(); var registry = EditorFieldEditors.CreateDefault();
            var optional = new PropertyBinding("7"); var required = new PropertyBinding("8"); var text = new PropertyBinding("\"hello\""); var nullable = new PropertyBinding("null");
            var withDefault = new PropertyBinding("9");
            var contexts = new[]
            {
                new FieldEditorContext(new("optional", new(typeof(int))), optional, registry),
                new FieldEditorContext(new("required", new(typeof(int)), isRequired: true), required, registry),
                new FieldEditorContext(new("text", new(typeof(string))), text, registry),
                new FieldEditorContext(new("nullable", new(typeof(int?), allowNull: true)), nullable, registry),
                new FieldEditorContext(new("default", new(typeof(int)), defaultValue: JsonSerializer.SerializeToElement(5)), withDefault, registry)
            };
            var leases = contexts.Select(context => registry.Resolve(context.Field)(context)).ToArray();
            var rows = contexts.Select((context, index) => new FieldEditorRow { Context = context, Label = context.Field.Id, Editor = leases[index].Control }).ToArray();
            var panel = new StackPanel(); foreach (var row in rows) panel.Children.Add(row);
            var window = new Window { Content = panel, Width = 700, Height = 500 }; window.Show(); TimelinePump(window);
            try
            {
                Assert.That(nullable.Commits, Is.Zero); Assert.That(nullable.Value.Json!.Value.ValueKind, Is.EqualTo(JsonValueKind.Null));
                contexts[0].Text = ""; Assert.That(await contexts[0].CommitTextAsync(), Is.True); Assert.That(optional.Value.IsProvided, Is.False);
                contexts[1].Text = ""; Assert.That(await contexts[1].CommitTextAsync(), Is.False); Assert.That(required.Value.Json!.Value.GetInt32(), Is.EqualTo(8));
                contexts[2].Text = ""; Assert.That(await contexts[2].CommitTextAsync(), Is.True); Assert.That(text.Value.Json!.Value.GetString(), Is.Empty);
                var disabledReset = rows[1].GetVisualDescendants().OfType<Button>().Single(item => item.Name == "UseDefault"); Assert.That(disabledReset.IsEnabled, Is.False);
                contexts[4].Text = "-";
                rows[4].GetVisualDescendants().OfType<Button>().Single(item => item.Name == "UseDefault").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.That(withDefault.Value.Json!.Value.GetInt32(), Is.EqualTo(5)); Assert.That(withDefault.Commits, Is.EqualTo(1)); Assert.That(contexts[4].HasDraft, Is.False);
                rows[3].GetVisualDescendants().OfType<Button>().Single(item => item.Name == "UseDefault").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.That(nullable.Value.IsProvided, Is.False);
            }
            finally { window.Close(); foreach (var context in contexts) context.Dispose(); foreach (var lease in leases) lease.Dispose(); }
            return true;
        }, CancellationToken.None);
    }

    [Test]
    public async Task GeneratedCheckboxIsCenteredInTheEditorColumnAtWideAndNarrowWidths()
    {
        var ui = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(EditorFormTestApplication).Assembly);
        await ui.Dispatch<bool>(async () =>
        {
            PrepareGroupTheme(); var registry = EditorFieldEditors.CreateDefault();
            var binding = new PropertyBinding("true");
            using var context = new FieldEditorContext(new("enabled", new(typeof(bool))), binding, registry);
            using var lease = registry.Resolve(context.Field)(context);
            var checkbox = (CheckBox)lease.Control;
            var row = new FieldEditorRow { Context = context, Label = "Enabled", Editor = checkbox };
            var window = new Window { Content = row, Width = 700, Height = 150 }; window.Show(); TimelinePump(window);
            try
            {
                void CheckCenter()
                {
                    var column = row.GetVisualDescendants().OfType<ContentControl>().Single(item => item.Name == "FieldEditor");
                    var x = checkbox.TranslatePoint(default, column)!.Value.X;
                    Assert.That(x + checkbox.Bounds.Width / 2, Is.EqualTo(column.Bounds.Width / 2).Within(1));
                }
                CheckCenter(); window.Width = 350; TimelinePump(window); CheckCenter();
                checkbox.IsChecked = false; Assert.That(binding.Value.Json!.Value.GetBoolean(), Is.False);
            }
            finally { window.Close(); }
            return true;
        }, CancellationToken.None);
    }

    private sealed class PropertyBinding(string json) : IFieldBinding
    {
        public FieldValue Value { get; private set; } = new(JsonSerializer.Deserialize<JsonElement>(json));
        public int Commits { get; private set; }
        public void ReplaceExternally(string json) { Value = new(JsonSerializer.Deserialize<JsonElement>(json)); Changed?.Invoke(this, EventArgs.Empty); }
        public FieldValue Read() => Value;
        public event EventHandler? Changed;
        public Task<ValueIssue?> CommitAsync(FieldValue value, CancellationToken token)
        {
            token.ThrowIfCancellationRequested(); Value = value; Commits++; Changed?.Invoke(this, EventArgs.Empty);
            return Task.FromResult<ValueIssue?>(null);
        }
    }

    [TestCase("{}")]
    [TestCase("[]")]
    [TestCase("{\"a\":null}")]
    [TestCase("[1,\"two\"]")]
    [TestCase("{\"tiny\":1e-40}")]
    [TestCase("{\"huge\":123456789012345678901234567890}")]
    public void UntypedUninferableValuesKeepTheExistingSourceEditor(string value)
    {
        var registry = EditorFieldEditors.CreateDefault(); var binding = new PropertyBinding(value);
        var field = new FieldDescriptor("custom", new(typeof(JsonElement)));
        using var context = new FieldEditorContext(field, binding, registry);
        using var lease = registry.Resolve(field)(context);
        Assert.That(lease.Control, Is.TypeOf<TextBox>());
        Assert.That(((TextBox)lease.Control).Text, Is.EqualTo(value));
        Assert.That(binding.Commits, Is.Zero);
    }

    [Test]
    public async Task UntypedHomogeneousListUsesStructuredRowsAndKeepsOtherValues()
    {
        var ui = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(EditorFormTestApplication).Assembly);
        await ui.Dispatch<bool>(async () =>
        {
            PrepareGroupTheme(); var registry = EditorFieldEditors.CreateDefault();
            var binding = new PropertyBinding("[{\"amount\":1,\"id\":\"first\"},{\"amount\":2,\"id\":\"second\"}]");
            var field = new FieldDescriptor("custom", new(typeof(JsonElement)));
            using var context = new FieldEditorContext(field, binding, registry);
            using var lease = registry.Resolve(field)(context);
            var window = new Window { Content = lease.Control, Width = 800, Height = 700 };
            window.Styles.Add(new StyleInclude(new Uri("avares://GalNet.Avalonia.Controls/")) { Source = new Uri("avares://GalNet.Avalonia.Controls/Styles/SchemaForm.axaml") });
            window.Show(); TimelinePump(window);
            try
            {
                var list = (StructuredFieldEditor)((ContentControl)lease.Control).Content!; list.IsExpanded = true; TimelinePump(window);
                var row = list.GetVisualDescendants().OfType<StructuredFieldEditor>().First(editor => !ReferenceEquals(editor, list));
                row.IsExpanded = true; TimelinePump(window);
                var amount = row.GetVisualDescendants().OfType<SchemaForm>().First().Contexts.Single(item => item.Field.Id == "amount");
                amount.Text = "3"; Assert.That(await amount.CommitTextAsync(), Is.True);
                Assert.That(binding.Value.Json!.Value[0].GetProperty("amount").GetInt32(), Is.EqualTo(3));
                Assert.That(binding.Value.Json.Value[0].GetProperty("id").GetString(), Is.EqualTo("first"));
                Assert.That(binding.Value.Json.Value[1].GetProperty("amount").GetInt32(), Is.EqualTo(2));
            }
            finally { window.Close(); }
            return true;
        }, CancellationToken.None);
    }

    [Test]
    public async Task UntypedFieldUsesOneLabelAcrossStructuredAndFallbackViews()
    {
        var ui = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(EditorFormTestApplication).Assembly);
        await ui.Dispatch<bool>(() =>
        {
            PrepareGroupTheme(); var registry = EditorFieldEditors.CreateDefault(); var binding = new PropertyBinding("{\"amount\":1}");
            var field = new FieldDescriptor("custom", new(typeof(JsonElement)));
            var form = new SchemaForm { Schema = [field], Registry = registry, Binding = _ => binding };
            var window = new Window { Content = form, Width = 800, Height = 700 };
            window.Styles.Add(new StyleInclude(new Uri("avares://GalNet.Editor/")) { Source = new Uri("avares://GalNet.Editor/Controls/AuthorFormStyles.axaml") });
            window.Show(); TimelinePump(window);
            try
            {
                var row = form.GetVisualDescendants().OfType<FieldEditorRow>().First();
                var label = row.Children.OfType<ContentControl>().Single(control => control.Name == "FieldLabel");
                Assert.That(label.IsVisible, Is.False, "The structured editor already displays its own label.");
                binding.ReplaceExternally("[]"); TimelinePump(window);
                Assert.That(label.IsVisible, Is.True, "The source fallback needs the outer label.");
            }
            finally { window.Close(); }
            return Task.FromResult(true);
        }, CancellationToken.None);
    }

    [Test]
    public async Task UntypedShapeChangeDoesNotDiscardPendingFieldInput()
    {
        var ui = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(EditorFormTestApplication).Assembly);
        await ui.Dispatch<bool>(() =>
        {
            PrepareGroupTheme(); var registry = EditorFieldEditors.CreateDefault(); var binding = new PropertyBinding("{\"amount\":1}");
            var field = new FieldDescriptor("custom", new(typeof(JsonElement)));
            using var context = new FieldEditorContext(field, binding, registry);
            using var lease = registry.Resolve(field)(context);
            var window = new Window { Content = lease.Control, Width = 800, Height = 700 };
            window.Styles.Add(new StyleInclude(new Uri("avares://GalNet.Avalonia.Controls/")) { Source = new Uri("avares://GalNet.Avalonia.Controls/Styles/SchemaForm.axaml") });
            window.Show(); TimelinePump(window);
            try
            {
                var editor = (StructuredFieldEditor)((ContentControl)lease.Control).Content!; editor.IsExpanded = true; TimelinePump(window);
                var amount = editor.GetVisualDescendants().OfType<SchemaForm>().First().Contexts.Single(item => item.Field.Id == "amount");
                amount.Text = "3";
                binding.ReplaceExternally("{\"amount\":1,\"added\":true}"); TimelinePump(window);
                Assert.That(((ContentControl)lease.Control).Content, Is.SameAs(editor));
                Assert.That(amount.Text, Is.EqualTo("3"));
                Assert.That(amount.HasDraft, Is.True);
            }
            finally { window.Close(); }
            return Task.FromResult(true);
        }, CancellationToken.None);
    }

    [Test]
    public async Task UntypedObjectUsesStructuredFieldsAndPreservesSiblingValues()
    {
        var ui = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(EditorFormTestApplication).Assembly);
        await ui.Dispatch<bool>(async () =>
        {
            PrepareGroupTheme();
            var registry = EditorFieldEditors.CreateDefault();
            var binding = new PropertyBinding("{\"amount\":1,\"nested\":{\"name\":\"old\"},\"large\":9007199254740993}");
            var field = new FieldDescriptor("custom", new(typeof(JsonElement)));
            using var context = new FieldEditorContext(field, binding, registry);
            using var lease = registry.Resolve(field)(context);
            var window = new Window { Content = lease.Control, Width = 800, Height = 700 };
            window.Styles.Add(new StyleInclude(new Uri("avares://GalNet.Avalonia.Controls/")) { Source = new Uri("avares://GalNet.Avalonia.Controls/Styles/SchemaForm.axaml") });
            window.Show(); TimelinePump(window);
            try
            {
                var editor = (StructuredFieldEditor)((ContentControl)lease.Control).Content!; editor.IsExpanded = true; TimelinePump(window);
                var form = editor.GetVisualDescendants().OfType<SchemaForm>().First();
                var amount = form.Contexts.Single(item => item.Field.Id == "amount");
                amount.Text = "2"; Assert.That(await amount.CommitTextAsync(), Is.True);
                Assert.That(binding.Value.Json!.Value.GetProperty("amount").GetInt32(), Is.EqualTo(2));
                Assert.That(binding.Value.Json.Value.GetProperty("large").GetRawText(), Is.EqualTo("9007199254740993"));
                Assert.That(binding.Value.Json.Value.GetProperty("nested").GetProperty("name").GetString(), Is.EqualTo("old"));
                Assert.That(binding.Commits, Is.EqualTo(1));
                editor.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "JsonMode").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); TimelinePump(window);
                var source = editor.GetVisualDescendants().OfType<TextBox>().Single();
                source.Text = "{\"amount\":2,\"newField\":true}";
                source.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter, KeyModifiers = KeyModifiers.Control });
                Assert.That(binding.Value.Json.Value.GetProperty("newField").GetBoolean(), Is.True, "Adding an untyped member must remain possible.");
                TimelinePump(window);
                var updated = (StructuredFieldEditor)((ContentControl)lease.Control).Content!;
                updated.IsExpanded = true; TimelinePump(window);
                Assert.That(updated.GetVisualDescendants().OfType<SchemaForm>().First().Contexts.Any(item => item.Field.Id == "newField"), Is.True, "New members must appear in the refreshed form.");
            }
            finally { window.Close(); }
            return true;
        }, CancellationToken.None);
    }

    [Test]
    public async Task TransformListUsesRegisteredElementControlAndRejectsReorderedEditors()
    {
        var ui = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(EditorFormTestApplication).Assembly);
        await ui.Dispatch<bool>(async () =>
        {
            PrepareGroupTheme(); var binding = new PropertyBinding("[{\"X\":1,\"opaque\":true},{\"X\":2}]");
            var field = new FieldDescriptor("items", new(typeof(List<LayerTransform>)));
            var form = new SchemaForm { Schema = [field], Registry = EditorFieldEditors.CreateDefault(), Binding = _ => binding };
            var window = new Window { Content = form, Width = 800, Height = 700 };
            window.Styles.Add(new StyleInclude(new Uri("avares://GalNet.Avalonia.Controls/")) { Source = new Uri("avares://GalNet.Avalonia.Controls/Styles/SchemaForm.axaml") });
            window.Show(); TimelinePump(window);
            try
            {
                var list = (StructuredFieldEditor)form.Editors.Single().Control; list.IsExpanded = true; TimelinePump(window);
                var inputs = NumericControlTestSupport.NamedInputs(list, "TransformX").ToArray();
                Assert.That(inputs, Has.Length.EqualTo(2));
                inputs[0].Text = "3"; PressGroupKey(inputs[0], Key.Enter); TimelinePump(window);
                Assert.That(binding.Value.Json!.Value[0].GetProperty("X").GetSingle(), Is.EqualTo(3));
                Assert.That(binding.Value.Json.Value[0].GetProperty("opaque").GetBoolean(), Is.True);
                list.GetVisualDescendants().OfType<Button>().First(item => item.Name == "down").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); TimelinePump(window);
                Assert.That(binding.Value.Json.Value[0].GetProperty("X").GetSingle(), Is.EqualTo(2));
                inputs[0].Text = "99"; PressGroupKey(inputs[0], Key.Enter);
                Assert.That(binding.Value.Json.Value[0].GetProperty("X").GetSingle(), Is.EqualTo(2));
                Assert.That(binding.Commits, Is.EqualTo(2));
                list.GetVisualDescendants().OfType<Button>().Single(item => item.Name == "add").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); TimelinePump(window);
                var added = NumericControlTestSupport.NamedInputs(list, "TransformX").Last();
                Assert.That(added.Text, Is.EqualTo("0")); added.Text = "4"; PressGroupKey(added, Key.Enter);
                Assert.That(binding.Value.Json.Value[2].GetProperty("X").GetSingle(), Is.EqualTo(4));
            }
            finally { window.Close(); }
            return true;
        }, CancellationToken.None);
    }

    [Test]
    public async Task CompactObjectOffersRepairWhenAnotherInvalidMemberBlocksLocalEditing()
    {
        var ui = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(EditorFormTestApplication).Assembly);
        await ui.Dispatch<bool>(async () =>
        {
            PrepareGroupTheme(); var binding = new PropertyBinding("{\"Count\":\"bad\",\"Name\":3,\"opaque\":true}");
            var field = new FieldDescriptor("details", new(typeof(DocumentOptions)));
            var form = new SchemaForm { Schema = [field], Registry = EditorFieldEditors.CreateDefault(), Binding = _ => binding };
            var window = new Window { Content = form, Width = 800, Height = 700 };
            window.Styles.Add(new StyleInclude(new Uri("avares://GalNet.Avalonia.Controls/")) { Source = new Uri("avares://GalNet.Avalonia.Controls/Styles/SchemaForm.axaml") });
            window.Show(); TimelinePump(window);
            try
            {
                var editor = (StructuredFieldEditor)form.Editors.Single().Control; editor.RepairText = "Repair"; editor.IsExpanded = true; TimelinePump(window);
                var repair = editor.GetVisualDescendants().OfType<Button>().Single(item => item.Name == "JsonMode"); Assert.That(repair.IsVisible, Is.False);
                var name = editor.GetVisualDescendants().OfType<SchemaForm>().Single().Contexts.Single(item => item.Field.Id == "name");
                name.Text = "repaired"; Assert.That(await name.CommitTextAsync(), Is.False); Assert.That(binding.Commits, Is.Zero);
                Assert.That(repair.IsVisible, Is.True, "The root validation error must reveal the source repair path.");
                repair.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); TimelinePump(window);
                var source = editor.GetVisualDescendants().OfType<TextBox>().Single(); source.Text = "{\"Count\":1,\"Name\":\"repaired\",\"opaque\":true}";
                source.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter, KeyModifiers = KeyModifiers.Control });
                Assert.That(binding.Commits, Is.EqualTo(1)); Assert.That(binding.Value.Json!.Value.GetProperty("Count").GetInt32(), Is.EqualTo(1));
                Assert.That(binding.Value.Json.Value.GetProperty("opaque").GetBoolean(), Is.True);
            }
            finally { window.Close(); }
            return true;
        }, CancellationToken.None);
    }
}
