using System.Linq.Expressions;
using Avalonia.Data;

namespace GalNet.Avalonia.GameView.MarkupExtensions;

/// <summary>A typed localization source and its compiled value binding.</summary>
public sealed class PlayerTextSource
{
    private readonly Func<string, string?> _resolve;
    private readonly Func<string, string?, CompiledBinding> _bind;

    private PlayerTextSource(Func<string, string?> resolve, Func<string, string?, CompiledBinding> bind, object? owner)
        => (_resolve, _bind, Owner) = (resolve, bind, owner);

    public object? Owner { get; }
    public string? GetText(string key) => _resolve(key);
    internal CompiledBinding Bind(string key, string? format = null) => _bind(key, format);

    public static PlayerTextSource Create<T>(Func<string, T> resolve, Expression<Func<T, string?>> value, Func<T, string?> read) where T : class
    {
        ArgumentNullException.ThrowIfNull(resolve);
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(read);
        return new PlayerTextSource(key => read(resolve(key)),
            (key, format) => CompiledBinding.Create(value, source: resolve(key), stringFormat: format), resolve.Target);
    }
}

/// <summary>Host supplies observable text values; shared pages retain English fallbacks.</summary>
public sealed class PlayerTextExtension(string key, string fallback)
{
    public static PlayerTextSource? Source { get; set; }

    public object ProvideValue(IServiceProvider serviceProvider) => CreateBinding(key, fallback);

    internal static object CreateBinding(string key, string fallback, string? stringFormat = null) =>
        Source is { } source ? source.Bind(key, stringFormat) : fallback;
}
