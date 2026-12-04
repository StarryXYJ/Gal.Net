using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace GalNet.GameApp.Styles;

internal sealed partial class PlayerDimensions : ResourceDictionary
{
    public PlayerDimensions() => AvaloniaXamlLoader.Load(this);
}
