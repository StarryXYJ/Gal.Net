namespace GalNet.Core.Assets;

/// <summary>Compiled path-to-resource mapping for an entry file and its dependent files.</summary>
public sealed class AssetFileSetMeta : DependentAssetMeta
{
    public List<AssetFileSetEntry> Files { get; set; } = [];
}

public sealed record AssetFileSetEntry(string Path, string AssetId);
