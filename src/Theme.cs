using System.Windows;
using System.Windows.Media;

namespace Vel;

/// <summary>Turns the user's colors into the brushes the window uses.</summary>
public static class Theme
{
    public static Color Frame { get; private set; }

    public static void Apply(Settings s)
    {
        var c = s.Colors;
        var frame = Parse(c.Frame, "#161D2B");
        var toolbar = Parse(c.Toolbar, "#222C3F");
        var field = Parse(c.Field, "#2E3A52");
        var text = Parse(c.Text, "#E8ECF4");
        var accent = Parse(c.Accent, "#FF9466");
        Frame = frame;

        var r = Application.Current.Resources;
        r["FrameBrush"] = c.Gradient
            ? Freeze(new LinearGradientBrush(frame, Parse(c.Frame2, "#25304A"), new Point(0, 0), new Point(1, 1)))
            : Solid(frame);
        r["ToolbarBrush"] = Solid(toolbar);
        r["FieldBrush"] = Solid(field);
        r["AccentBrush"] = Solid(accent);
        r["OnAccentBrush"] = Solid(Readable(Colors.White, accent));

        // Text stays readable even if someone picks, say, white text on a white toolbar.
        var onFrame = Readable(text, frame);
        var onToolbar = Readable(text, toolbar);
        r["FrameTextBrush"] = Solid(Mix(onFrame, frame, .15));
        r["FrameHoverBrush"] = Solid(Fade(onFrame, .12));
        r["TextBrush"] = Solid(onToolbar);
        r["MutedBrush"] = Solid(Mix(onToolbar, toolbar, .35));
        r["HoverBrush"] = Solid(Fade(onToolbar, .11));
        r["LineBrush"] = Solid(Fade(onToolbar, .16));
        r["FieldTextBrush"] = Solid(Readable(text, field));

        r["Radius"] = new CornerRadius(s.Radius);
        r["SmallRadius"] = new CornerRadius(Math.Min(s.Radius, 6));
        r["UiFont"] = new FontFamily(s.Font + ", Segoe UI");
    }

    public static Color Parse(string? hex, string fallback)
    {
        try { return (Color)ColorConverter.ConvertFromString(hex ?? fallback); }
        catch (FormatException) { return (Color)ColorConverter.ConvertFromString(fallback); }
    }

    static Color Readable(Color text, Color back) =>
        Contrast(text, back) >= 3 ? text : Contrast(Colors.White, back) > Contrast(Colors.Black, back) ? Colors.White : Color.FromRgb(20, 20, 22);

    static double Contrast(Color a, Color b)
    {
        double x = Luminance(a), y = Luminance(b);
        return (Math.Max(x, y) + .05) / (Math.Min(x, y) + .05);
    }

    static double Luminance(Color c) => .2126 * Channel(c.R) + .7152 * Channel(c.G) + .0722 * Channel(c.B);
    static double Channel(byte v) { var x = v / 255d; return x <= .03928 ? x / 12.92 : Math.Pow((x + .055) / 1.055, 2.4); }
    static Color Fade(Color c, double alpha) => Color.FromArgb((byte)(alpha * 255), c.R, c.G, c.B);
    static Color Mix(Color a, Color b, double t) =>
        Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
    static Brush Solid(Color c) => Freeze(new SolidColorBrush(c));
    static Brush Freeze(Brush b) { b.Freeze(); return b; }
}
