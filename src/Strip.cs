using System.Windows;
using System.Windows.Controls;

namespace Vel;

/// <summary>Layout values the tab strip hands down to its panels and tabs.</summary>
public static class Strip
{
    const FrameworkPropertyMetadataOptions Down = FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsMeasure;

    public static readonly DependencyProperty VerticalProperty = DependencyProperty.RegisterAttached("Vertical", typeof(bool), typeof(Strip), new FrameworkPropertyMetadata(false, Down));
    public static bool GetVertical(DependencyObject o) => (bool)o.GetValue(VerticalProperty);
    public static void SetVertical(DependencyObject o, bool v) => o.SetValue(VerticalProperty, v);

    public static readonly DependencyProperty TabWidthProperty = DependencyProperty.RegisterAttached("TabWidth", typeof(double), typeof(Strip), new FrameworkPropertyMetadata(220d, Down));
    public static double GetTabWidth(DependencyObject o) => (double)o.GetValue(TabWidthProperty);
    public static void SetTabWidth(DependencyObject o, double v) => o.SetValue(TabWidthProperty, v);

    /// <summary>True once a tab is so narrow that only its icon fits.</summary>
    public static readonly DependencyProperty CompactProperty = DependencyProperty.RegisterAttached("Compact", typeof(bool), typeof(Strip), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));
    public static bool GetCompact(DependencyObject o) => (bool)o.GetValue(CompactProperty);
    public static void SetCompact(DependencyObject o, bool v) => o.SetValue(CompactProperty, v);
}

/// <summary>Tabs side by side, shrinking together as they fill the row, or stacked in a column.</summary>
public sealed class TabPanel : Panel
{
    const double Space = 4, Narrowest = 30, CompactBelow = 84;

    protected override Size MeasureOverride(Size room)
    {
        var count = InternalChildren.Count;
        if (count == 0) return new Size();

        if (Strip.GetVertical(this))
        {
            var width = double.IsInfinity(room.Width) ? Strip.GetTabWidth(this) : room.Width;
            double height = 0;
            foreach (UIElement child in InternalChildren)
            {
                Strip.SetCompact(child, width < CompactBelow);
                child.Measure(new Size(width, double.PositiveInfinity));
                height += child.DesiredSize.Height + Space;
            }
            return new Size(width, height);
        }

        var each = Strip.GetTabWidth(this);
        if (!double.IsInfinity(room.Width)) each = Math.Max(Narrowest, Math.Min(each, (room.Width - Space * count) / count));
        double tallest = 0;
        foreach (UIElement child in InternalChildren)
        {
            Strip.SetCompact(child, each < CompactBelow);
            child.Measure(new Size(each, room.Height));
            tallest = Math.Max(tallest, child.DesiredSize.Height);
        }
        return new Size(Math.Min((each + Space) * count, room.Width), tallest);
    }

    protected override Size ArrangeOverride(Size size)
    {
        double at = 0;
        var count = InternalChildren.Count;
        if (count == 0) return size;
        var vertical = Strip.GetVertical(this);
        var each = Math.Max(Narrowest, Math.Min(Strip.GetTabWidth(this), (size.Width - Space * count) / count));
        foreach (UIElement child in InternalChildren)
        {
            if (vertical)
            {
                child.Arrange(new Rect(0, at, size.Width, child.DesiredSize.Height));
                at += child.DesiredSize.Height + Space;
            }
            else
            {
                child.Arrange(new Rect(at, 0, each, size.Height));
                at += each + Space;
            }
        }
        return size;
    }
}

/// <summary>The tabs, with the new-tab button right behind the last one.</summary>
public sealed class FollowPanel : Panel
{
    protected override Size MeasureOverride(Size room)
    {
        UIElement tabs = InternalChildren[0], button = InternalChildren[1];
        button.Measure(room);
        var b = button.DesiredSize;
        if (Strip.GetVertical(this))
        {
            tabs.Measure(new Size(room.Width, Math.Max(0, room.Height - b.Height)));
            return new Size(Math.Max(tabs.DesiredSize.Width, b.Width), tabs.DesiredSize.Height + b.Height);
        }
        tabs.Measure(new Size(Math.Max(0, room.Width - b.Width), room.Height));
        return new Size(tabs.DesiredSize.Width + b.Width, Math.Max(tabs.DesiredSize.Height, b.Height));
    }

    protected override Size ArrangeOverride(Size size)
    {
        UIElement tabs = InternalChildren[0], button = InternalChildren[1];
        var b = button.DesiredSize;
        if (Strip.GetVertical(this))
        {
            var h = Math.Min(tabs.DesiredSize.Height, Math.Max(0, size.Height - b.Height));
            tabs.Arrange(new Rect(0, 0, size.Width, h));
            button.Arrange(new Rect(0, h, size.Width, b.Height));
        }
        else
        {
            var w = Math.Min(tabs.DesiredSize.Width, Math.Max(0, size.Width - b.Width));
            tabs.Arrange(new Rect(0, 0, w, size.Height));
            button.Arrange(new Rect(w, 0, b.Width, size.Height));
        }
        return size;
    }
}
