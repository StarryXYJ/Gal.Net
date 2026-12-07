using Avalonia;
using Avalonia.Media;
using GalNet.Avalonia.Themes;

namespace GalNet.Sample.CrossPlatform;

/// <summary>Registers the fonts shipped with the cross-platform Sample application.</summary>
public static class DefaultFonts
{
    private const string EmbeddedFamilyName = "Noto Sans CJK SC";

    public static AppBuilder WithDefaultFonts(this AppBuilder builder)
    {
        var options = GameTypography.CreateFontManagerOptions("fonts:Inter#Inter");
        var fallbacks = options.FontFallbacks ?? Array.Empty<FontFallback>();
        options.FontFallbacks =
        [
            new FontFallback { FontFamily = CreateEmbeddedFamily() },
            .. fallbacks
        ];
        return builder.WithInterFont().With(options);
    }

    private static FontFamily CreateEmbeddedFamily()
    {
        var assemblyName = typeof(DefaultFonts).Assembly.GetName().Name
            ?? throw new InvalidOperationException("The Sample application assembly has no name.");
        return new FontFamily($"avares://{assemblyName}/Assets/Fonts#{EmbeddedFamilyName}");
    }
}
