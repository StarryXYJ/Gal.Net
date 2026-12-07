using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;

namespace GalNet.Sample.CrossPlatform.Views;

public sealed class AdaptiveSaveSlotGrid : UniformGrid
{
    private const int PageCapacity = SampleCustomization.PageSize;
    private const double TargetCardAspectRatio = 16d / 9;

    protected override Size MeasureOverride(Size availableSize)
    {
        if (double.IsFinite(availableSize.Width) && double.IsFinite(availableSize.Height)
            && availableSize.Width > 0 && availableSize.Height > 0)
        {
            var maximumColumns = this.FindResource("GalNet.Theme.CardColumns") is int configured
                ? Math.Clamp(configured, 2, 4)
                : 4;
            var viewportAspectRatio = availableSize.Width / availableSize.Height;
            var columns = Enumerable.Range(2, maximumColumns - 1)
                .MinBy(candidate =>
                {
                    var rows = (PageCapacity + candidate - 1) / candidate;
                    var cardAspectRatio = viewportAspectRatio * rows / candidate;
                    return Math.Abs(Math.Log(cardAspectRatio / TargetCardAspectRatio));
                });
            SetCurrentValue(ColumnsProperty, columns);
            SetCurrentValue(RowsProperty, (PageCapacity + columns - 1) / columns);
        }

        return base.MeasureOverride(availableSize);
    }
}
