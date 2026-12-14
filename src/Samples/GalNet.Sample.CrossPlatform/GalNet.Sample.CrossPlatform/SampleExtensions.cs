using GalNet.Avalonia.GameView.Page;
using GalNet.GameHost.Content;
using GalNet.Presentation.Abstractions.View;
using GalNet.Project.Contracts;
using GalNet.Sample.CrossPlatform.Presentation;
#if GALNET_GAME_DEBUG
using GalNet.Runtime.Engine;
#endif

namespace GalNet.GameApp;

public static partial class SampleCustomization
{
#if GALNET_GAME_DEBUG
    static partial void ConfigureProjectDebug(Dictionary<string, DebugReplayBehavior> instructions) =>
        instructions[ScreenshotSchema.TypeId] = DebugReplayBehavior.Ignore;
#endif

    static partial void ConfigureProjectExecution(GameRegistration registration, GamePage page, GameContent content,
        Func<string, string>? screenshotDirectory) =>
        registration.RegisterImplementation(new SampleScreenshotModule(page,
            () => (screenshotDirectory ?? Presentation.SampleScreenshotOutput.GetHostDirectory)(content.Graph.Name)));
}
