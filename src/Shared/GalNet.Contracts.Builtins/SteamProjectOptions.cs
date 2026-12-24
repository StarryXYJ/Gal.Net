using GalNet.Core.Configuration;
using GalNet.Core.Parameters;

namespace GalNet.Contracts.Builtins;

/// <summary>Author-provided Steam configuration; no Steam SDK dependency is required.</summary>
public sealed class SteamProjectOptions
{
    public bool Enabled { get; set; }
    public long AppId { get; set; }
    public List<string> Achievements { get; set; } = [];

    public static ConfigurationSection<SteamProjectOptions> Section { get; } = new("galnet.steam",
    [
        new("enabled", new(typeof(bool)), editor: new(ValueEditorIds.Toggle)),
        new("appId", new(typeof(long)), editor: new(ValueEditorIds.Numeric)),
        new("achievements", new(typeof(List<string>), allowNull: false,
            jsonOptions: BuiltinJson.CreateOptions()))
    ], Validate, jsonResolver: BuiltinJson.Resolver);

    private static void Validate(SteamProjectOptions options)
    {
        if (options.AppId < 0 || options.AppId > uint.MaxValue || (options.Enabled && options.AppId == 0))
            throw new InvalidDataException("Steam requires a valid App ID when enabled.");
        if (options.Achievements is null || options.Achievements.Any(string.IsNullOrWhiteSpace))
            throw new InvalidDataException("Steam achievement IDs must be nonblank.");
        if (options.Achievements.Distinct(StringComparer.Ordinal).Count() != options.Achievements.Count)
            throw new InvalidDataException("Steam achievement IDs must be unique.");
    }
}
