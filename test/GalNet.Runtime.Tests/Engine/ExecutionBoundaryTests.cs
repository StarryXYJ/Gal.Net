using System.Text.Json;
using GalNet.Core.Entry;
using GalNet.Core.Execution;
using GalNet.Core.Graph;
using GalNet.Core.Primitives;
using GalNet.Core.Runtime;
using GalNet.Runtime.Engine;
using GalNet.Runtime.Runtime;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace GeneralTest.Runtime;

public sealed class ExecutionBoundaryTests
{
    [Test, NonParallelizable]
    public async Task UnregisteredInstructionsWarnAndSkipWithoutStoppingFollowingInstructions()
    {
        var sink = new CaptureSink();
        var previous = Log.Logger;
        using var logger = new LoggerConfiguration().WriteTo.Sink(sink).CreateLogger();
        Log.Logger = logger;
        try
        {
            var group = new Group { Id = "entry", Entries =
            [
                new PrimitiveEntry("project.absent", JsonSerializer.SerializeToElement(new { secret = "private" })) { StableId = "missing" },
                new PrimitiveEntry("project.increment", JsonSerializer.SerializeToElement(new { }))
            ] };
            var runtime = new GameRuntime(null, group.Id);
            runtime.SetVariable("save.count", 0);
            await using var engine = new GameEngine(new Graph { RootNodeId = group.Id, Nodes = [group] }, runtime, new CounterDispatcher());
            await engine.AdvanceAsync();
            Assert.That(runtime.GetVariable("save.count")!.AsInt(), Is.EqualTo(1));
            Assert.That(engine.State, Is.EqualTo(GameEngineState.Completed));
            Assert.That(sink.Events, Has.Count.EqualTo(1));
            var text = sink.Events[0].RenderMessage();
            Assert.That(sink.Events[0].Level, Is.EqualTo(LogEventLevel.Warning));
            Assert.That(text, Does.Contain("project.absent").And.Contain("missing").And.Not.Contain("private"));
        }
        finally { Log.Logger = previous; }
    }

    private sealed class CaptureSink : ILogEventSink
    {
        public List<LogEvent> Events { get; } = [];
        public void Emit(LogEvent logEvent) => Events.Add(logEvent);
    }

    [Test]
    public async Task CustomDispatcher_CanExecuteAndRestoreWithoutPresentationServices()
    {
        var group = new Group
        {
            Id = "entry",
            Entries = [new PrimitiveEntry("project.increment", JsonSerializer.SerializeToElement(new { }))]
        };
        var runtime = new GameRuntime(null, group.Id);
        runtime.SetVariable("save.count", 0);
        await using var engine = new GameEngine(new Graph { RootNodeId = group.Id, Nodes = [group] }, runtime, new CounterDispatcher());
        var start = engine.CreateSaveData();

        await engine.AdvanceAsync();
        Assert.That(engine.Runtime.GetVariable("save.count")!.AsInt(), Is.EqualTo(1));
        Assert.That(engine.State, Is.EqualTo(GameEngineState.Completed));

        await engine.RestoreFromAsync(start);
        Assert.That(engine.Runtime.GetVariable("save.count")!.AsInt(), Is.Zero);
        await engine.AdvanceAsync();
        Assert.That(engine.Runtime.GetVariable("save.count")!.AsInt(), Is.EqualTo(1));
    }

    [Test]
    public void RuntimeAssembly_DoesNotDependOnPresentationOrBuiltinImplementations()
    {
        var references = typeof(GameEngine).Assembly.GetReferencedAssemblies().Select(reference => reference.Name).ToArray();
        Assert.That(references.Where(name => name is not null &&
            (name.StartsWith("GalNet.Presentation.", StringComparison.Ordinal) ||
             name.StartsWith("GalNet.Avalonia.", StringComparison.Ordinal) ||
             name is "GalNet.Primitives.Builtins" or "GalNet.Contracts.Builtins")), Is.Empty);
        Assert.That(typeof(IGameContext).GetProperties().Select(property => property.Name), Does.Not.Contain("SceneInstances"));
        Assert.That(typeof(GameState).Assembly.GetExportedTypes().Select(type => type.Namespace),
            Does.Not.Contain("GalNet.Core.Scene").And.Not.Contain("GalNet.Core.Audio").And.Not.Contain("GalNet.Core.Gallery").And.Not.Contain("GalNet.Core.Variants"));
    }

    private sealed class CounterDispatcher : IPrimitiveDispatcher
    {
        public IReadOnlyCollection<EntryDefinition> Primitives => [];
        public bool CanExecute(string primitiveType) => primitiveType == "project.increment";
        public bool TryGetEntry(string primitiveType, out EntryDefinition? entry) { entry = null; return false; }

        public PrimitiveInstance Dispatch(PrimitiveEntry entry, IGameContext runtime, CancellationToken cancellationToken,
            PrimitiveInvocationMode mode = PrimitiveInvocationMode.Normal)
        {
            var instance = new ImmediatePrimitiveInstance(() =>
                runtime.SetVariable("save.count", runtime.GetVariable("save.count")!.AsInt() + 1), batchId: entry.BatchId);
            instance.Dispatch(mode);
            return instance;
        }
    }
}
