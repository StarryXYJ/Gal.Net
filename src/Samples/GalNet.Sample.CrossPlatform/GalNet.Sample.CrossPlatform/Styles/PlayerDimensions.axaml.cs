using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace GalNet.Sample.CrossPlatform.Styles;

internal sealed partial class PlayerDimensions : ResourceDictionary
{
    public PlayerDimensions() => AvaloniaXamlLoader.Load(this);
}
