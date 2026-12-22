using System.Runtime.CompilerServices;
using Dock.Model.Mvvm.Controls;
using GalNet.Editor.Dock;

namespace GeneralTest.Editor;

public class DockLayoutSerializerTests
{
    [Test]
    public void Serialize_AllowsNonFiniteDockValues()
    {
        var layout = new RootDock { Proportion = double.NaN };

        var serialized = new DockLayoutSerializer().Serialize(layout);

        Assert.That(serialized, Does.Contain("\"NaN\""));
        Assert.That(DockLayoutSerializer.Deserialize(serialized), Is.Not.Null);
    }

    [Test]
    public void Serialize_DoesNotRetainRuntimeDockObjects()
    {
        var serializer = new DockLayoutSerializer();
        var layout = SerializeTemporaryLayout(serializer);

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        Assert.That(layout.TryGetTarget(out _), Is.False);
        GC.KeepAlive(serializer);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference<RootDock> SerializeTemporaryLayout(DockLayoutSerializer serializer)
    {
        var layout = new RootDock();
        serializer.Serialize(layout);
        return new(layout);
    }
}
