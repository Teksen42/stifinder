using System.Windows;
using System.Windows.Controls;

namespace Stifinder.App.Controls;

/// <summary>Lays the steps of a path in a row. When there is no room, the first steps go and the last ones stay.</summary>
internal sealed class CrumbPanel : Panel
{
    protected override Size MeasureOverride(Size availableSize)
    {
        double height = 0;
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(new Size(double.PositiveInfinity, availableSize.Height));
            height = Math.Max(height, child.DesiredSize.Height);
        }

        var width = InternalChildren.Cast<UIElement>().Skip(FirstShown(availableSize.Width)).Sum(child => child.DesiredSize.Width);
        return new Size(Math.Min(width, availableSize.Width), height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var first = FirstShown(finalSize.Width);
        double x = 0;
        for (var i = 0; i < InternalChildren.Count; i++)
        {
            var child = InternalChildren[i];
            var width = i < first ? 0 : Math.Min(child.DesiredSize.Width, finalSize.Width - x);
            child.Arrange(new Rect(x, 0, Math.Max(0, width), i < first ? 0 : finalSize.Height));
            x += width;
        }

        return finalSize;
    }

    private int FirstShown(double available)
    {
        var width = 0.0;
        for (var i = InternalChildren.Count - 1; i >= 0; i--)
        {
            width += InternalChildren[i].DesiredSize.Width;
            if (width > available + 0.5 && i < InternalChildren.Count - 1)
            {
                return i + 1;
            }
        }

        return 0;
    }
}
