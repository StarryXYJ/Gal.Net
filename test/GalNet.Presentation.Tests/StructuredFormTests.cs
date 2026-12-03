using System.Text.Json;
using System.Text.Json.Serialization;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Avalonia.VisualTree;
using GalNet.Core.Parameters;
using GalNet.Game.Controls.Forms;

namespace GeneralTest.Presentation;

public sealed class StructuredFormTests
{
    [JsonConverter(typeof(ConstructedScalarConverter))]
    public readonly struct ConstructedScalar
    {
        public ConstructedScalar() => Number = 17;
        public ConstructedScalar(int number) => Number = number;
        public int Number { get; }
    }

    public sealed class ConstructedScalarConverter : JsonConverter<ConstructedScalar>
    {
        public override ConstructedScalar Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => new(reader.GetInt32());
        public override void Write(Utf8JsonWriter writer, ConstructedScalar value, JsonSerializerOptions options) => writer.WriteNumberValue(value.Number);
    }

    [Test]
    public void StructureCacheKeepsFactoriesFromEachDescriptor()
    {
        var options = new JsonSerializerOptions { TypeInfoResolver = ScalarJsonContext.Default };
        var first = new ValueDescriptor(typeof(ConstructedScalar[]), jsonOptions: options).WithInitialValueFactory(() => new ConstructedScalar(17));
        var second = new ValueDescriptor(typeof(ConstructedScalar[]), jsonOptions: options).WithInitialValueFactory(() => new ConstructedScalar(29));
        using var resolver = new ValueStructureResolver();
        var firstElement = resolver.Resolve(new("first", first)).Element!.Value;
        var secondElement = resolver.Resolve(new("second", second)).Element!.Value;
        Assert.That(firstElement.TryCreateInitialValue(typeof(ConstructedScalar), out var firstValue), Is.True);
        Assert.That(secondElement.TryCreateInitialValue(typeof(ConstructedScalar), out var secondValue), Is.True);
        Assert.That(((ConstructedScalar)firstValue!).Number, Is.EqualTo(17));
        Assert.That(((ConstructedScalar)secondValue!).Number, Is.EqualTo(29));
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    public async Task ArrayInitialValuePreservesCustomStructConstructor(int factoryMode)
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(ThemeTestApplication).Assembly);
        await session.Dispatch<bool>(() =>
        {
            var descriptor = factoryMode == 2 ? GeneratedScalarOptions.Schema.Single().Value : new ValueDescriptor(typeof(ConstructedScalar[]));
            descriptor = descriptor.WithJsonOptions(new JsonSerializerOptions { TypeInfoResolver = ScalarJsonContext.Default });
            if (factoryMode == 1) descriptor = descriptor.WithInitialValueFactory(static () => new ConstructedScalar());
            var binding = new Binding("[]");
            var form = Form(new("values", descriptor), binding);
            var window = Mount(form);
            try
            {
                var editor = (StructuredFieldEditor)form.Editors.Single().Control;
                editor.IsExpanded = true;
                Pump(window);
                Click(editor, "add");
                Pump(window);
                Assert.That(binding.Value.Json!.Value[0].GetInt32(), Is.EqualTo(17));
            }
            finally { window.Close(); }
            return Task.FromResult(true);
        }, CancellationToken.None);
    }

    [Test]
    public async Task CopyingSemanticScalarElementsKeepsTheirMetadataForTheHostCopyOperation()
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(ThemeTestApplication).Assembly);
        await session.Dispatch<bool>(async () =>
        {
            var element = new FieldDescriptor("element", new(typeof(string)), semantic: FieldValueSemantic.LocalizedText);
            var descriptor = new ValueDescriptor(typeof(JsonElement)).WithStructure(ValueStructure.Sequence(element));
            var registry = EditorRegistry.CreateDefault(copyValue: (valueDescriptor, value) =>
            {
                using var document = new ValueDocument(new("copy", valueDescriptor), value);
                Assert.That(document.GetIterator().Count(property => property.Field.Semantic == FieldValueSemantic.LocalizedText), Is.EqualTo(1));
                return new FieldCopy(Json("""{"element":"copied-key"}"""));
            });
            var binding = new Binding("""["original-key"]"""); var form = Form(new("texts", descriptor), binding, registry); var window = Mount(form);
            try
            {
                var editor = (StructuredFieldEditor)form.Editors.Single().Control; editor.IsExpanded = true; Pump(window);
                Click(editor, "copy"); Pump(window);
                Assert.That(binding.Value.Json!.Value[1].GetString(), Is.EqualTo("copied-key"));
            }
            finally { window.Close(); }
            return true;
        }, CancellationToken.None);
    }

    [Test]
    public async Task ExplicitEncodedStructuresKeepTheirRepresentationAndDoNotRebuildOnLeafEdits()
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(ThemeTestApplication).Assembly);
        await session.Dispatch<bool>(async () =>
        {
            var descriptor = new ValueDescriptor(typeof(JsonElement)).WithStructure(ValueStructure.ForType(typeof(StructuredDetails), allowsJsonString: true));
            var binding = new Binding { Value = new(JsonSerializer.SerializeToElement("""{"caption":"before","extension":9007199254740993}""")) };
            var form = Form(new("encoded", descriptor), binding); var window = Mount(form);
            try
            {
                var editor = (StructuredFieldEditor)form.Editors.Single().Control; editor.IsExpanded = true; Pump(window);
                var title = editor.GetVisualDescendants().OfType<SchemaForm>().Single().Contexts.Single(context => context.Field.Id == "caption");
                title.Text = "after"; Assert.That(await title.CommitTextAsync(), Is.True); Pump(window);
                Assert.That(editor.GetVisualDescendants().OfType<SchemaForm>().Single().Contexts.Single(context => context.Field.Id == "caption"), Is.SameAs(title));
                title.Text = "again"; Assert.That(await title.CommitTextAsync(), Is.True);
                using var result = JsonDocument.Parse(binding.Value.Json!.Value.GetString()!);
                Assert.That(result.RootElement.GetProperty("caption").GetString(), Is.EqualTo("again"));
                Assert.That(result.RootElement.GetProperty("extension").GetInt64(), Is.EqualTo(9007199254740993));
                binding.Value = new(JsonSerializer.SerializeToElement("[1,2]"));
                form.Schema = [new("array", new ValueDescriptor(typeof(JsonElement)).WithStructure(ValueStructure.ForType(typeof(int[]), allowsJsonString: true)))];
                binding.Notify(); editor = (StructuredFieldEditor)form.Editors.Single().Control; editor.IsExpanded = true; Pump(window);
                Click(editor, "down"); Pump(window);
                using var array = JsonDocument.Parse(binding.Value.Json!.Value.GetString()!);
                Assert.That(array.RootElement[0].GetInt32(), Is.EqualTo(2));
            }
            finally { window.Close(); }
            return true;
        }, CancellationToken.None);
    }

    [Test]
    public async Task MapsUseSharedValueMetadataKeepSpecialKeysAndRejectDuplicateRenamesWithoutLosingInput()
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(ThemeTestApplication).Assembly);
        await session.Dispatch<bool>(async () =>
        {
            var binding = new Binding("""{"0":1,"":2,"a/b~c":3}""");
            var form = Form(new("dictionary", new(typeof(Dictionary<string, int>))), binding); var window = Mount(form);
            try
            {
                var editor = (StructuredFieldEditor)form.Editors.Single().Control;
                Assert.That(form.Editors.Single().ShowSeparateLabel, Is.False);
                editor.IsExpanded = true; Pump(window);
                Assert.That(binding.Commits, Is.Zero);
                var keys = editor.GetVisualDescendants().OfType<TextBox>().Where(input => input.Name == "MapKey").ToArray();
                Assert.That(keys.Select(input => input.Text), Is.EqualTo(new[] { "0", "", "a/b~c" }));
                var values = editor.GetVisualDescendants().OfType<SchemaForm>().ToArray();
                var stale = values[0].Contexts.Single();
                var value = values[2].Contexts.Single(); value.Text = "7";
                Assert.That(await value.CommitTextAsync(), Is.True);
                Assert.That(binding.Value.Json!.Value.GetProperty("a/b~c").GetInt32(), Is.EqualTo(7));
                keys = editor.GetVisualDescendants().OfType<TextBox>().Where(input => input.Name == "MapKey").ToArray();
                keys[0].Text = "a/b~c";
                keys[0].RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter }); Pump(window);
                Assert.That(form.Contexts.Single().Issue!.Code, Is.EqualTo("structure.keyDuplicate"));
                Assert.That(keys[0].Text, Is.EqualTo("a/b~c")); Assert.That(binding.Commits, Is.EqualTo(1));
                keys[0].Text = "renamed";
                keys[0].RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter }); Pump(window);
                Assert.That(binding.Value.Json!.Value.TryGetProperty("0", out _), Is.False);
                Assert.That(binding.Value.Json.Value.GetProperty("renamed").GetInt32(), Is.EqualTo(1));
                Assert.That(await stale.CommitAsync(new(Json("9"))), Is.False, "A structural rename invalidates old child bindings.");
                Assert.That(binding.Value.Json.Value.GetProperty("").GetInt32(), Is.EqualTo(2));
                var newKey = editor.GetVisualDescendants().OfType<TextBox>().Single(input => input.Name == "MapNewKey"); newKey.Text = "new";
                Click(editor, "add"); Pump(window);
                Assert.That(binding.Value.Json!.Value.GetProperty("new").GetInt32(), Is.Zero);
            }
            finally { window.Close(); }
            return true;
        }, CancellationToken.None);
    }

    [Test]
    public async Task NestedDtoUsesWireNamesOverridesAndUnknownJsonWithoutCreatingOrWritingOnOpen()
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(ThemeTestApplication).Assembly);
        await session.Dispatch<bool>(async () =>
        {
            StructuredDetails.Constructions = 0;
            var binding = new Binding("{\"caption\":\"old\",\"Level\":4,\"opaque\":{\"keep\":true}}");
            var registry = EditorRegistry.CreateDefault(); var roots = 0; var members = 0;
            registry.RegisterDto<StructuredDetails>(context => { roots++; return new(context.CreateDefaultForm()); });
            registry.RegisterMember<StructuredDetails>(item => item.Level, context => { members++; return DefaultFieldEditors.CreateNumeric(context); });
            var form = Form(new("details", new(typeof(StructuredDetails))), binding, registry);
            var window = Mount(form);
            try
            {
                var editor = (StructuredFieldEditor)form.Editors.Single().Control;
                Assert.That(editor.Content, Is.Null); Assert.That(binding.Commits, Is.Zero); Assert.That(StructuredDetails.Constructions, Is.Zero);
                editor.IsExpanded = true; Dispatcher.UIThread.RunJobs(); window.UpdateLayout();
                Assert.That(roots, Is.EqualTo(1)); Assert.That(members, Is.EqualTo(1)); Assert.That(StructuredDetails.Constructions, Is.Zero);
                var nested = editor.GetVisualDescendants().OfType<SchemaForm>().Single();
                var caption = nested.Contexts.Single(context => context.Field.Id == "caption");
                ((TextBox)nested.Editors.Single(item => item.Context == caption).Control).Text = "edited";
                Assert.That(await caption.CommitTextAsync(), Is.True);
                Assert.That(binding.Value.Json!.Value.GetProperty("caption").GetString(), Is.EqualTo("edited"));
                Assert.That(binding.Value.Json.Value.GetProperty("Level").GetInt32(), Is.EqualTo(4));
                Assert.That(binding.Value.Json.Value.TryGetProperty("level", out _), Is.False);
                Assert.That(binding.Value.Json.Value.GetProperty("opaque").GetProperty("keep").GetBoolean(), Is.True);
                Assert.That(binding.Commits, Is.EqualTo(1));
                editor.IsExpanded = false; Dispatcher.UIThread.RunJobs();
                Assert.That(await caption.CommitValueAsync("late"), Is.False); Assert.That(editor.Content, Is.Null);
                editor.IsExpanded = true; Dispatcher.UIThread.RunJobs(); Assert.That(binding.Commits, Is.EqualTo(1));
            }
            finally { window.Close(); }
            Assert.That(binding.Subscribers, Is.Zero);
            return true;
        }, CancellationToken.None);
    }

    [Test]
    public async Task ListsEditAddRemoveAndMoveWithObsoleteIndexBindingsRejected()
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(ThemeTestApplication).Assembly);
        await session.Dispatch<bool>(async () =>
        {
            var binding = new Binding("[1,2]"); var form = Form(new("items", new(typeof(List<int>))), binding);
            var window = Mount(form);
            try
            {
                var editor = (StructuredFieldEditor)form.Editors.Single().Control; editor.IsExpanded = true; Pump(window);
                var rows = editor.GetVisualDescendants().OfType<SchemaForm>().ToArray(); Assert.That(rows, Has.Length.EqualTo(2));
                var old = rows[0].Contexts.Single(); old.Text = "5"; Assert.That(await old.CommitTextAsync(), Is.True);
                Assert.That(binding.Value.Json!.Value[0].GetInt32(), Is.EqualTo(5));
                Assert.That(rows[1].Contexts.Single().IsEnabled, Is.True);
                Click(editor, "down"); Pump(window); Assert.That(binding.Value.Json.Value.EnumerateArray().Select(item => item.GetInt32()), Is.EqualTo(new[] { 2, 5 }));
                Assert.That(await old.CommitValueAsync(9), Is.False); Assert.That(binding.Commits, Is.EqualTo(2));
                Click(editor, "add"); Pump(window); Assert.That(binding.Value.Json.Value[2].GetInt32(), Is.EqualTo(0));
                Click(editor, "remove"); Pump(window); Assert.That(binding.Value.Json.Value.EnumerateArray().Select(item => item.GetInt32()), Is.EqualTo(new[] { 5, 0 }));
                Assert.That(binding.Commits, Is.EqualTo(4));
            }
            finally { window.Close(); }
            Assert.That(binding.Subscribers, Is.Zero); return true;
        }, CancellationToken.None);
    }

    [Test]
    public async Task ExternalArrayChangeCancelsPendingElementCommitBeforeItCanOverwriteTheNewOrder()
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(ThemeTestApplication).Assembly);
        await session.Dispatch<bool>(async () =>
        {
            var binding = new Binding("[1,2]"); var completion = new TaskCompletionSource();
            binding.Commit = async (value, token) => { await completion.Task.WaitAsync(token); token.ThrowIfCancellationRequested(); binding.Value = value; binding.Notify(); return null; };
            var form = Form(new("items", new(typeof(int[]))), binding); var window = Mount(form);
            try
            {
                var editor = (StructuredFieldEditor)form.Editors.Single().Control; editor.IsExpanded = true; Pump(window);
                var field = editor.GetVisualDescendants().OfType<SchemaForm>().First().Contexts.Single(); field.Text = "9";
                var pending = field.CommitTextAsync();
                binding.Value = new(Json("[7,8]")); binding.Notify(); Pump(window);
                Assert.That(await pending, Is.False); Assert.That(binding.Value.Json!.Value[0].GetInt32(), Is.EqualTo(7));
                Assert.That(await field.CommitValueAsync(99), Is.False);
            }
            finally { completion.TrySetResult(); window.Close(); }
            Assert.That(binding.Subscribers, Is.Zero); return true;
        }, CancellationToken.None);
    }

    [Test]
    public async Task PresenceActionsKeepOmittedDefaultAndNullDistinctAndRevertOnlyTheInput()
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(ThemeTestApplication).Assembly);
        await session.Dispatch<bool>(async () =>
        {
            var binding = new Binding(); var form = Form(new("optional", new(typeof(int?)), defaultValue: Json("5")), binding); var window = Mount(form);
            try
            {
                Assert.That(((TextBox)form.Editors.Single().Control).Text, Is.EqualTo("5")); Assert.That(binding.Value.IsProvided, Is.False); Assert.That(binding.Commits, Is.Zero);
                var actions = form.GetVisualDescendants().OfType<FieldEditorActions>().Single();
                Click(actions, "UseDefault"); Assert.That(binding.Value.Json!.Value.GetInt32(), Is.EqualTo(5));
                Click(actions, "SetNull"); Assert.That(binding.Value.Json!.Value.ValueKind, Is.EqualTo(JsonValueKind.Null));
                Click(actions, "OmitField"); Assert.That(binding.Value.IsProvided, Is.False);
                ((TextBox)form.Editors.Single().Control).Text = "-"; Assert.That(await form.Contexts.Single().CommitTextAsync(), Is.False);
                Click(actions, "RevertDraft"); Assert.That(form.Contexts.Single().HasDraft, Is.False); Assert.That(binding.Commits, Is.EqualTo(3));
                Assert.That(((TextBox)form.Editors.Single().Control).Text, Is.EqualTo("5"));
            }
            finally { window.Close(); }
            return true;
        }, CancellationToken.None);
    }

    [Test]
    public async Task JsonFallbackIsMultilineAndUnsupportedHintsDoNotRemoveTheOtherFields()
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(ThemeTestApplication).Assembly);
        await session.Dispatch<bool>(async () =>
        {
            var binding = new Binding("{\"x\":1}"); var form = Form(new("value", new(typeof(Dictionary<string, int>)), editor: new(ValueEditorIds.Json)), binding); var window = Mount(form);
            try
            {
                var input = (TextBox)form.Editors.Single().Control; Assert.That(input.AcceptsReturn, Is.True); Assert.That(form.Editors.Single().IsJsonFallback, Is.True);
                input.Text = "{"; Assert.That(await form.Contexts.Single().CommitTextAsync(), Is.False); Assert.That(binding.Commits, Is.Zero);
                input.Text = "{\"x\":2}"; input.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter }); Assert.That(binding.Commits, Is.Zero);
                input.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter, KeyModifiers = KeyModifiers.Control }); Assert.That(binding.Value.Json!.Value.GetProperty("x").GetInt32(), Is.EqualTo(2));
                form.Schema = [new("value", new(typeof(Dictionary<string, int>)), editor: new("unavailable.editor"))];
                Assert.That(form.Diagnostics.Single().Code, Is.EqualTo("editor.fallback")); Assert.That(form.Editors, Has.Count.EqualTo(1));
                binding.Value = new(Json("\"before\"")); form.Schema = [new("value", new(typeof(string)), editor: new("unavailable.editor"))]; binding.Notify();
                input = (TextBox)form.Editors.Single().Control; Assert.That(input.Text, Is.EqualTo("\"before\""));
                input.Text = "\"after\""; Assert.That(await form.Contexts.Single().CommitTextAsync(), Is.True);
                Assert.That(binding.Value.Json!.Value.GetString(), Is.EqualTo("after"));
            }
            finally { window.Close(); }
            return true;
        }, CancellationToken.None);
    }

    [Test]
    public async Task RecursiveAndLongCollectionsHaveBoundedLazyJsonFallbacks()
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(ThemeTestApplication).Assembly);
        await session.Dispatch(() =>
        {
            var binding = new Binding("{}"); var form = Form(new("root", new(typeof(StructuredDetails))), binding); var window = Mount(form);
            try
            {
                var current = (StructuredFieldEditor)form.Editors.Single().Control; var levels = 0;
                while (true)
                {
                    current.IsExpanded = true; Pump(window); levels++;
                    var nested = current.GetVisualDescendants().OfType<SchemaForm>().First();
                    var next = nested.Editors.Single(item => item.Context.Field.Id == "child").Control;
                    if (next is not StructuredFieldEditor structure) { Assert.That(next.Tag, Is.EqualTo("schema.json")); break; }
                    current = structure; Assert.That(levels, Is.LessThan(9));
                }
                Assert.That(levels, Is.EqualTo(8)); Assert.That(binding.Commits, Is.Zero);
                form.Schema = [new("items", new(typeof(int[])))]; binding.Value = new(JsonSerializer.SerializeToElement(Enumerable.Range(0, 201).ToArray())); binding.Notify();
                var list = (StructuredFieldEditor)form.Editors.Single().Control; list.IsExpanded = true; Pump(window);
                Assert.That(list.Content, Is.TypeOf<TextBox>()); Assert.That(binding.Commits, Is.Zero);
            }
            finally { window.Close(); }
            Assert.That(binding.Subscribers, Is.Zero);
        }, CancellationToken.None);
    }

    private static SchemaForm Form(FieldDescriptor field, Binding binding, EditorRegistry? registry = null) => new() { Schema = [field], Registry = registry ?? EditorRegistry.CreateDefault(), Binding = _ => binding };
    private static JsonElement Json(string text)
    {
        using var document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }
    private static void Pump(Window window) { Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); }
    private static void Click(Control root, string name) => root.GetVisualDescendants().OfType<Button>().First(button => button.Name == name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    private static Window Mount(Control control)
    {
        var window = new Window { Content = control, Width = 900, Height = 900 };
        window.Styles.Add(new FluentTheme());
        window.Styles.Add(new StyleInclude(new Uri("avares://GalNet.Avalonia.Controls/")) { Source = new Uri("avares://GalNet.Avalonia.Controls/Styles/SchemaForm.axaml") });
        window.Show(); Pump(window); return window;
    }
    private sealed class Binding(string? json = null) : IFieldBinding
    {
        private EventHandler? _changed;
        public FieldValue Value { get; set; } = json is null ? default : new(Json(json));
        public int Subscribers { get; private set; }
        public int Commits { get; private set; }
        public Func<FieldValue, CancellationToken, Task<ValueIssue?>>? Commit { get; set; }
        public FieldValue Read() => Value;
        public event EventHandler? Changed { add { Subscribers++; _changed += value; } remove { Subscribers--; _changed -= value; } }
        public void Notify() => _changed?.Invoke(this, EventArgs.Empty);
        public Task<ValueIssue?> CommitAsync(FieldValue value, CancellationToken token)
        { Commits++; if (Commit is { } commit) return commit(value, token); Value = value; Notify(); return Task.FromResult<ValueIssue?>(null); }
    }
}

[GenerateFieldSchema]
public partial class GeneratedScalarOptions
{
    [Field(0)] public StructuredFormTests.ConstructedScalar[] Values { get; set; }
}

[JsonSerializable(typeof(StructuredFormTests.ConstructedScalar[]))]
[JsonSerializable(typeof(StructuredFormTests.ConstructedScalar))]
internal partial class ScalarJsonContext : JsonSerializerContext;

[GenerateFieldSchema]
public partial class StructuredDetails
{
    public static int Constructions { get; set; }
    public StructuredDetails() => Constructions++;
    [Field(0), JsonPropertyName("caption")] public string Title { get; set; } = "";
    [Field(1)] public int Level { get; set; } = 3;
    [Field(2)] public StructuredDetails? Child { get; set; }
}
