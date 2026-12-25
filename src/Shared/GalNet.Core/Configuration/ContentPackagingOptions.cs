using GalNet.Core.Parameters;

namespace GalNet.Core.Configuration;

/// <summary>Explicit roots and dynamic-reference declarations used by publication.</summary>
public sealed class ContentPackagingOptions
{
    public long MaxPakBytes { get; set; } = 128 * 1024 * 1024;
    public List<string> IncludeResources { get; set; } = [];
    public List<string> DeclaredCompleteResources { get; set; } = [];
    /// <summary>Video playback capability selected for the game distribution.</summary>
    public string VideoProfile { get; set; } = "extended";

    public static ConfigurationSection<ContentPackagingOptions> Section { get; } = new("galnet.packaging",
    [new("maxPakBytes", new(typeof(long))), new("includeResources", new(typeof(List<string>))),
        new("declaredCompleteResources", new(typeof(List<string>))),
        new("videoProfile", new(typeof(string), allowNull: false, choices: ["none", "basic", "extended", "full"]), editor: new(ValueEditorIds.Choice))], value =>
    {
        if (value.MaxPakBytes < 1 || value.IncludeResources is null || value.DeclaredCompleteResources is null
            || value.VideoProfile is not ("none" or "basic" or "extended" or "full"))
            throw new InvalidDataException("Packaging requires a positive PAK size, non-null resource lists, and a valid video profile.");
    });
}
