using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Roda.Common;
using Sincere.Engine;
using Path = System.IO.Path;

namespace Sincere.App;

/// <summary>The colours of one theme: thirteen plain ones, then what a button is filled with at rest, under the pointer and pressed.</summary>
internal sealed class Palette
{
    private readonly Brush[] plain;
    public readonly Brush Rise, Raised, Sunken, Bar;

    public Palette(int[] plain, uint[] raised, uint[] sunken, uint[]? rise = null, uint[]? bar = null)
    {
        this.plain = [.. plain.Select(c => Plain(0xFF000000 | (uint)c))];
        (Raised, Sunken) = (Shaded(raised, 0.5), Shaded(sunken, 0.35));
        Rise = rise is null ? this.plain[2] : Shaded(rise, 0.5);
        Bar = bar is null ? this.plain[1] : Shaded(bar, 0.5);
    }

    public Brush this[int i] => plain[i];

    public static Brush Plain(uint argb)
    {
        var b = new SolidColorBrush(Of(argb));
        b.Freeze();
        return b;
    }

    private static Color Of(uint argb) => Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);

    /// <summary>Lit from above: the first colour at the top, the last at the bottom.</summary>
    private static Brush Shaded(uint[] c, double middle)
    {
        var b = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(0, 1) };
        for (var i = 0; i < c.Length; i++) b.GradientStops.Add(new(Of(c[i]), i == 0 ? 0 : i == c.Length - 1 ? 1 : middle));
        b.Freeze();
        return b;
    }
}

/// <summary>A typeface at one of Roda's sizes.</summary>
internal sealed record Face(FontFamily Family, double Size, FontWeight Weight)
{
    public void On(TextBlock t) => (t.FontFamily, t.FontSize, t.FontWeight) = (Family, Size, Weight);
}

/// <summary>The theme picked in Roda's settings; without Roda, Windows' own choice of light or dark.</summary>
internal static class Theme
{
    private static readonly Dictionary<RodaTheme, Palette> palettes = new()
    {
        [RodaTheme.Dark] = new([0x171C27, 0x12171F, 0x1E2535, 0x2A3344, 0x313B4F, 0xE8A33D, 0xFFF6E2, 0xE6E9EF, 0xABB5C5, 0x5A6678, 0x7FB98A, 0xE8A33D, 0xD9776B],
            [0xFF36415C, 0xFF29334C, 0xFF1F2739], [0xFF1B2232, 0xFF252E42, 0xFF2E3850]),
        [RodaTheme.Light] = new([0xFFFFFF, 0xEEF0F5, 0xF5F6FA, 0xECDFBD, 0xD9DDE7, 0x8A6410, 0x12161F, 0x1D2330, 0x636B7D, 0x9AA1B0, 0x2E7D46, 0x8A6410, 0xB3382C],
            [0xFFFFFFFF, 0xFFF7F1E3, 0xFFE9DFC6], [0xFFDDCDA4, 0xFFE8DAB5, 0xFFF1E6C9], bar: [0xFFF5F6FA, 0xFFF5F6FA]),
        [RodaTheme.Glass] = new([0x1C212C, 0x14171F, 0x262C3A, 0x303848, 0x4A5468, 0xD4A94F, 0xF4F6FA, 0xF4F6FA, 0xB8C0D0, 0x8A94A8, 0x7FB98A, 0xE8A33D, 0xD9776B],
            [0x4DFFFFFF, 0x33FFFFFF, 0x1AFFFFFF], [0x26000000, 0x1AFFFFFF, 0x40FFFFFF]),
        [RodaTheme.MetalLight] = new([0xF0F1F3, 0xD9DCE1, 0xE9EBEE, 0xC9D3DF, 0x8E949C, 0x3C5F86, 0x1D2330, 0x1D2330, 0x4A505B, 0x8E949C, 0x26703D, 0x7A570C, 0xA83226],
            [0xFFFFFFFF, 0xFFF0F1F3, 0xFFCDD1D7], [0xFF9FAFC2, 0xFFB2C0D0, 0xFFC6D1DD], [0xFFF2F3F5, 0xFFD3D6DB], [0xFFE2E4E8, 0xFFCFD2D7]),
        [RodaTheme.MetalDark] = new([0x2C3036, 0x24282D, 0x3A3F46, 0x4A5058, 0x5D636C, 0x8FB4DE, 0xE8EAEE, 0xE8EAEE, 0xA9AFB8, 0x7A828D, 0x7FB98A, 0xE8A33D, 0xE58B7F],
            [0xFF646B75, 0xFF4E545D, 0xFF383D44], [0xFF2C3846, 0xFF3A4859, 0xFF475870], [0xFF474D55, 0xFF363B42], [0xFF3A3F46, 0xFF2A2E34]),
    };

    private static readonly string settings = RodaSettings.SettingsFile;

    private static DateTime readAt;

    public static RodaTheme Current { get; private set; } = Read() ?? RodaTheme.Dark;

    private static Palette P => palettes[Current];

    public static bool IsLight => Current is RodaTheme.Light or RodaTheme.MetalLight;

    public static Brush Slate => P[0];
    public static Brush SlateDark => P[1];
    public static Brush SlateRise => P[2];
    public static Brush Line => P[4];
    public static Brush Amber => P[5];
    public static Brush WhiteWarm => P[6];
    public static Brush Text => P[7];
    public static Brush TextDim => P[8];
    public static Brush TextFaint => P[9];
    public static Brush Good => P[10];
    public static Brush Warn => P[11];
    public static Brush Bad => P[12];

    /// <summary>True when the theme has changed since the last look. A file that is being written is read next time.</summary>
    public static bool Changed()
    {
        if (Read() is not { } now || now == Current) return false;
        Current = now;
        return true;
    }

    /// <summary>The colours under the names that Roda's styles (Roda-Look) ask for.</summary>
    public static void Give(ResourceDictionary to)
    {
        to["RodaBarText"] = Text;
        to["RodaBarMuted"] = TextDim;
        to["RodaBarLine"] = Line;
        to["RodaBarHoverLine"] = TextFaint;
        to["RodaBarAmber"] = to["RodaAccent"] = Amber;
        to["RodaBarRise"] = P.Rise;
        to["RodaBarBack"] = P.Bar;
        to["SettingsContentBackground"] = SlateRise;
        to["MenuHeaderButtonRaised"] = P.Raised;
        to["MenuHeaderButtonSunken"] = P.Sunken;
    }

    /// <summary>Null when nothing new can be said.</summary>
    private static RodaTheme? Read()
    {
        if (Environment.GetEnvironmentVariable("IANITOR_THEME") is { Length: > 0 } wanted) return RodaThemes.Named(wanted);
        try
        {
            if (!File.Exists(settings)) return WindowIcon.ProgramsAreLight ? RodaTheme.MetalLight : RodaTheme.Dark;
            var written = File.GetLastWriteTimeUtc(settings);
            if (written == readAt) return null;
            // Shared with everything: Roda must always be able to write it.
            using var file = new StreamReader(new FileStream(settings, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
            var theme = RodaThemes.FromSettings(file.ReadToEnd());
            if (theme is not null) readAt = written;
            return theme;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    public static readonly Face Ui = new(RodaFonts.Text, RodaFonts.LargeSize, FontWeights.Normal), UiBold = new(RodaFonts.Text, RodaFonts.LargeSize, FontWeights.SemiBold),
        Head = new(RodaFonts.Text, RodaFonts.MediumTitleSize, FontWeights.SemiBold), Small = new(RodaFonts.Small, RodaFonts.NoteSize, FontWeights.Normal),
        Credit = new(RodaFonts.Small, RodaFonts.SmallSize, FontWeights.Normal), Mono = new(RodaFonts.Mono, RodaFonts.MediumSize, FontWeights.Normal);

    /// <summary>Green, amber or red for each part: processors and graphics run hotter than disks and memory.</summary>
    public static Brush Temp(string kind, double? celsius)
    {
        if (celsius is not { } c) return TextDim;
        var (warn, bad) = kind switch { "storage" => (60, 70), "memory" or "board" => (70, 85), "battery" => (50, 60), _ => (80, 90) };
        return c >= bad ? Bad : c >= warn ? Warn : Good;
    }
}

/// <summary>Drawing that keeps thin lines sharp at every scale.</summary>
internal static class Paint
{
    public static void Fill(this DrawingContext g, Brush brush, Rect r)
    {
        if (r.Width <= 0 || r.Height <= 0) return;
        g.PushGuidelineSet(new([r.Left, r.Right], [r.Top, r.Bottom]));
        g.DrawRectangle(brush, null, r);
        g.Pop();
    }

    public static void Frame(this DrawingContext g, Brush brush, Rect r)
    {
        g.Fill(brush, new(r.X, r.Y, r.Width, 1));
        g.Fill(brush, new(r.X, r.Bottom - 1, r.Width, 1));
        g.Fill(brush, new(r.X, r.Y, 1, r.Height));
        g.Fill(brush, new(r.Right - 1, r.Y, 1, r.Height));
    }

    /// <summary>In the user's language. A value is often a list ("3.1 GHz base, 4.7 GHz max"): each part has its own words then.</summary>
    public static string Shown(string? text)
    {
        if (!RodaLanguage.Norwegian || string.IsNullOrEmpty(text)) return text ?? "";
        var parts = Regex.Split(text, "(, | - |; |\n)");
        var shown = Array.ConvertAll(parts, RodaLanguage.Text);
        var all = Enumerable.Range(0, parts.Length).All(i => i % 2 == 1 || shown[i] != parts[i]);
        return !all && RodaLanguage.Text(text) is { } whole && whole != text ? whole : string.Concat(shown);
    }

    public static FormattedText Words(string? text, Face font, Brush brush, Visual on, double width = 0, bool wrap = false, TextAlignment align = TextAlignment.Left)
    {
        var t = new FormattedText(Shown(text), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(font.Family, FontStyles.Normal, font.Weight, FontStretches.Normal), font.Size, brush,
            VisualTreeHelper.GetDpi(on).PixelsPerDip);
        if (width <= 0) return t;
        (t.MaxTextWidth, t.TextAlignment) = (width, align);
        if (!wrap) (t.MaxLineCount, t.Trimming) = (1, TextTrimming.CharacterEllipsis);
        return t;
    }

    /// <summary>One line in the middle of the field's height, or with <paramref name="wrap"/> as many as it takes from its top.</summary>
    public static void Write(this DrawingContext g, string? text, Face font, Rect r, Brush brush, Visual on, TextAlignment align = TextAlignment.Left, bool wrap = false)
    {
        if (string.IsNullOrEmpty(text) || r.Width <= 0) return;
        var t = Words(text, font, brush, on, r.Width, wrap, align);
        g.DrawText(t, new(r.X, wrap ? r.Y : r.Y + (r.Height - t.Height) / 2));
    }

    public static void Curve(this DrawingContext g, Pen pen, IReadOnlyList<Point> points)
    {
        if (points.Count < 2) return;
        var line = new StreamGeometry();
        using (var c = line.Open())
        {
            c.BeginFigure(points[0], false, false);
            c.PolyLineTo([.. points.Skip(1)], true, true);
        }
        g.DrawGeometry(null, pen, line);
    }
}

/// <summary>Line drawings, on a 24 by 24 field.</summary>
internal static class Icons
{
    private static readonly Dictionary<(string, Brush), ImageSource> made = [];

    public static ImageSource Get(string kind, Brush? brush = null)
    {
        var b = brush ?? Theme.Amber;
        return made.TryGetValue((kind, b), out var i) ? i : made[(kind, b)] = Draw(kind, b);
    }

    /// <summary>The picture as an element of a page.</summary>
    public static Image Picture(string kind, double size, Brush? brush = null) => new()
    {
        Source = Get(kind, brush), Width = IsBadge(kind) ? BadgeWidth : size, Height = IsBadge(kind) ? BadgeHeight : size, VerticalAlignment = VerticalAlignment.Center,
    };

    public static void Icon(this DrawingContext g, string kind, double x, double middle, double size)
    {
        var (w, h) = (WidthOf(kind, size), IsBadge(kind) ? BadgeHeight : size);
        g.DrawImage(Get(kind), new(x, middle - h / 2, w, h));
    }

    public static double WidthOf(string kind, double size) => IsBadge(kind) ? BadgeWidth : size;

    private const double BadgeWidth = 52, BadgeHeight = 22;

    private static bool IsBadge(string kind) => kind.StartsWith("badge:", StringComparison.Ordinal);

    /// <summary>A disk's kind in a cut box ("NVMe", "USB").</summary>
    private static void Badge(DrawingContext g, string text, Brush brush)
    {
        var box = new Rect(0, 0, BadgeWidth, BadgeHeight);
        g.DrawRectangle(Brushes.Transparent, null, box);
        g.DrawGeometry(brush, null, new GeometryGroup { FillRule = FillRule.EvenOdd, Children = { DecoGeometry.Chamfer(box, new(4), new(0)), DecoGeometry.Chamfer(box, new(4), new(1.3)) } });
        g.Write(text, Theme.Small with { Weight = FontWeights.Bold }, box, brush, new DrawingVisual(), TextAlignment.Center);
    }

    private static ImageSource Draw(string kind, Brush brush)
    {
        var all = new DrawingGroup();
        using (var g = all.Open())
            if (IsBadge(kind)) Badge(g, kind["badge:".Length..], brush);
            else
            {
                g.DrawRectangle(Brushes.Transparent, null, new(0, 0, 24, 24));
                Lines(g, kind, new Pen(brush, 1.8) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round });
            }
        var image = new DrawingImage(all);
        image.Freeze();
        return image;
    }

    private static void Lines(DrawingContext g, string kind, Pen p)
    {
        void L(double a, double b, double c, double d) => g.DrawLine(p, new(a, b), new(c, d));
        void R(double x, double y, double w, double h) => g.DrawRectangle(null, p, new(x, y, w, h));
        void E(double x, double y, double w, double h) => g.DrawEllipse(null, p, new(x + w / 2, y + h / 2), w / 2, h / 2);
        void Path(string data) => g.DrawGeometry(null, p, Geometry.Parse(data));
        switch (kind)
        {
            case "summary": R(3, 3, 7, 7); R(3, 14, 7, 7); R(14, 3, 7, 7); R(14, 14, 7, 7); break;
            case "windows": R(3, 4, 18, 16); L(3, 8, 21, 8); L(6.5, 6, 7.5, 6); L(9.5, 6, 10.5, 6); break;
            case "network": R(9, 2, 6, 5); R(2, 17, 6, 5); R(16, 17, 6, 5); L(12, 7, 12, 12); L(5, 12, 19, 12); L(5, 12, 5, 17); L(19, 12, 19, 17); break;
            case "save": R(4, 4, 16, 16); R(8, 4, 8, 5); R(7, 13, 10, 7); break;
            case "copy": R(8, 8, 12, 13); L(4, 16, 4, 3); L(4, 3, 15, 3); break;
            case "refresh": Path("M18.9,16 A8,8 0 1 1 18.1,6.9"); L(20, 6, 20.5, 11); L(20.5, 11, 15.5, 10.5); break;
            case "shield": Path("M12,2.5 L20,5.5 19,13 12,21.5 5,13 4,5.5 Z"); L(8.5, 12, 11, 14.5); L(11, 14.5, 15.5, 9.5); break;
            case "key": E(3, 8, 8, 8); L(11, 12, 21, 12); L(18, 12, 18, 16); L(21, 12, 21, 15); break;
            case "ban": E(3, 3, 18, 18); L(6, 6, 18, 18); break;
            case "cpu":
                R(6, 6, 12, 12); R(9.5, 9.5, 5, 5);
                foreach (var v in new[] { 9, 15 }) { L(v, 2, v, 6); L(v, 18, v, 22); L(2, v, 6, v); L(18, v, 22, v); }
                break;
            case "board": R(3, 3, 18, 18); R(7, 7, 5, 5); L(15, 7, 17, 7); L(15, 10, 17, 10); L(7, 16, 17, 16); L(12, 12, 12, 16); L(17, 12, 17, 16); break;
            case "memory":
                R(2, 7, 20, 9);
                foreach (var v in new[] { 6, 10, 14, 18 }) L(v, 10, v, 13);
                foreach (var v in new[] { 5, 9, 15, 19 }) L(v, 16, v, 19);
                break;
            case "gpu": R(2, 4, 20, 13); L(8, 21, 16, 21); L(12, 17, 12, 21); break;
            case "storage": E(4, 3, 16, 6); L(4, 6, 4, 18); L(20, 6, 20, 18); Path("M20,18 A8,3 0 0 1 4,18 M20,12 A8,3 0 0 1 4,12"); break;
            case "temp": R(10, 2, 4, 12); E(8, 13, 8, 8); L(12, 8, 12, 16); break;
            case "fan": E(10, 10, 4, 4); E(10.5, 2, 5, 8); E(14, 10.5, 8, 5); E(8.5, 14, 5, 8); E(2, 8.5, 8, 5); break;
            case "battery": R(2, 7, 18, 10); R(20, 10, 2, 4); L(6, 10, 6, 14); L(10, 10, 10, 14); break;
            case "flame": Path("M12,22 C10.4,22 6.7,18.6 6,17 C5.3,15.4 6.5,10.7 7,10 C7.5,9.3 9.5,12.5 10,12 C10.5,11.5 10.5,7.3 11,6 C11.5,4.7 13.5,1.6 14,2 C14.5,2.4 14.5,7.7 15,9 C15.5,10.3 17.6,10.9 18,12 C18.4,13.1 18.8,15.7 18,17 C17.2,18.3 13.6,22 12,22 Z"); break;
            case "graph": L(3, 3, 3, 21); L(3, 21, 21, 21); Path("M6,16 L10,10 14,13 20,5"); break;
            case "pulse": Path("M2,12 L7,12 10,5 14,19 17,12 22,12"); break;
            case "info": E(3, 3, 18, 18); L(12, 11, 12, 17); L(12, 7, 12, 7.2); break;
            case "send": R(3, 5, 18, 13); Path("M3,6 L12,13 21,6"); break;
            case "gear":
                E(8.5, 8.5, 7, 7); E(5, 5, 14, 14);
                for (var a = 0; a < 8; a++)
                {
                    var (x, y) = (Math.Cos(a * Math.PI / 4), Math.Sin(a * Math.PI / 4));
                    L(12 + 7 * x, 12 + 7 * y, 12 + 10 * x, 12 + 10 * y);
                }
                break;
            case "compare": R(3, 4, 7, 16); R(14, 4, 7, 16); break;
            default: R(4, 4, 16, 16); break;
        }
    }
}

internal sealed record Col(string? Head = null, int W = 0, bool Right = false, bool Key = false, bool Mono = false, int DropBelow = 0);

internal sealed record BarLine(string Label, double? Percent, string Text, Brush Colour);

internal sealed record Cell(string? Text, Brush? Colour = null, string? Sub = null, double? Bar = null, IReadOnlyList<BarLine>? Bars = null, bool Wrap = false)
{
    public static implicit operator Cell(string? text) => new(text);
}

internal sealed class Row(params Cell?[] cells)
{
    public Cell?[] Cells = cells;
    public bool Group, Note;
    public string? Icon, Nav;
    /// <summary>0: the table's own height. A row with a cell that wraps grows past it.</summary>
    public double H;
    public Action? Click;
}

/// <summary>The painted table: one element draws all its rows, lines, icons and bars.</summary>
internal sealed class Table : FrameworkElement
{
    private const double HeadHeight = 26, BarHeight = 10;

    public IReadOnlyList<Col> Cols;
    private readonly int rowH;
    private readonly Brush back;
    private IReadOnlyList<Row> rows = [];
    private double[] heights = [];

    public Table(int rowH, Brush back, params Col[] cols) => (this.rowH, this.back, Cols) = (rowH, back, cols);

    public Table(params Col[] cols) : this(30, Theme.Slate, cols) { }

    private double Top => Cols.Any(c => c.Head is not null) ? HeadHeight : 0;

    public void Set(IReadOnlyList<Row> now)
    {
        rows = now;
        // A painted table is silent to a screen reader; this is what it reads.
        AutomationProperties.SetName(this, string.Join("\n", rows.Select(r => string.Join(" ", r.Cells.Where(c => c is not null).Select(c => Paint.Shown(c!.Text) + " " + Paint.Shown(c.Sub) + string.Concat((c.Bars ?? []).Select(b => $" {Paint.Shown(b.Label)} {Paint.Shown(b.Text)}")))))));
        InvalidateMeasure();
        InvalidateVisual();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);

    protected override Size MeasureOverride(Size room)
    {
        var xs = Columns(room.Width);
        heights = [.. rows.Select(r =>
        {
            var h = r.H > 0 ? r.H : rowH;
            if (r.Group || r.Note) return h;
            for (var i = 0; i < Math.Min(Cols.Count, r.Cells.Length); i++)
                if (r.Cells[i] is { Wrap: true } c && xs[i].W > 0) h = Math.Max(h, Tall(c, i, Math.Max(40, xs[i].W - 16)) + 8 + (c.Sub is null ? 0 : 18));
            return h;
        })];
        return new(0, Top + heights.Sum() + 2);
    }

    private double Tall(Cell c, int column, double width) => Paint.Words(c.Text, FontOf(column), Theme.Text, this, width, wrap: true).Height;

    private Face FontOf(int column) => Cols[column].Mono ? Theme.Mono : Theme.Ui;

    private Row? At(double y)
    {
        var top = Top;
        for (var i = 0; i < rows.Count; i++)
        {
            if (y >= top && y < top + heights[i]) return rows[i];
            top += heights[i];
        }
        return null;
    }

    protected override void OnMouseMove(MouseEventArgs e) => Cursor = At(e.GetPosition(this).Y) is { } r && (r.Nav ?? (object?)r.Click) is not null ? Cursors.Hand : null;

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (At(e.GetPosition(this).Y) is not { } r) return;
        if (r.Click is not null) r.Click();
        else if (r.Nav is not null) (Window.GetWindow(this) as MainWindow)?.ShowPage(r.Nav);
    }

    private (double X, double W)[] Columns(double width)
    {
        bool Dropped(Col c) => c.DropBelow > 0 && width < c.DropBelow;
        var flexible = Cols.Count(c => c.W == 0);
        var share = flexible == 0 ? 0 : Math.Max(60, Math.Floor((width - Cols.Where(c => !Dropped(c)).Sum(c => c.W)) / flexible));
        var x = 0d;
        return [.. Cols.Select(c => { var w = Dropped(c) ? 0 : c.W > 0 ? c.W : share; x += w; return (x - w, w); })];
    }

    private static void Bar(DrawingContext g, double x, double middle, double w, double percent, Brush brush)
    {
        var r = new Rect(x, middle - BarHeight / 2, w, BarHeight);
        g.Fill(Theme.SlateDark, r);
        g.Frame(Theme.Line, r);
        g.Fill(brush, new(r.X + 1, r.Y + 1, Math.Floor(Math.Clamp(percent, 0, 100) / 100 * (w - 2)), BarHeight - 2));
    }

    protected override void OnRender(DrawingContext g)
    {
        var W = ActualWidth;
        g.DrawRectangle(back, null, new(RenderSize));
        var xs = Columns(W);
        var y = 0d;
        if (Top > 0)
        {
            for (var i = 0; i < Cols.Count; i++)
                if (xs[i].W > 16 && Cols[i].Head is { Length: > 0 } head)
                    g.Write(head, Theme.Small, new(xs[i].X + 8, 0, xs[i].W - 16, HeadHeight), Theme.TextDim, this, Cols[i].Right ? TextAlignment.Right : TextAlignment.Left);
            g.Fill(Theme.Line, new(0, HeadHeight - 1, W, 1));
            y = HeadHeight;
        }
        for (var n = 0; n < rows.Count; y += heights[n], n++)
        {
            var (r, h) = (rows[n], heights[n]);
            if (r.Group)
            {
                g.Fill(Theme.SlateDark, new(0, y, W, h));
                var tx = 10d;
                if (r.Icon is not null)
                {
                    g.Icon(r.Icon, 10, y + h / 2, 16);
                    tx = Icons.WidthOf(r.Icon, 16) + 18;
                }
                g.Write(r.Cells[0]?.Text, Theme.UiBold, new(tx, y, Math.Max(0, W - tx - 8), h), Theme.WhiteWarm, this);
                continue;
            }
            if (r.Note) g.Write(r.Cells[0]?.Text, Theme.Ui, new(8, y, Math.Max(0, W - 16), h), Theme.TextDim, this);
            else
                for (var i = 0; i < Math.Min(Cols.Count, r.Cells.Length); i++)
                    if (r.Cells[i] is { } cell && xs[i].W > 16) PaintCell(g, r, cell, i, xs, y, h);
            g.Fill(Theme.Line, new(0, y + h - 1, W, 1));
        }
    }

    private void PaintCell(DrawingContext g, Row r, Cell cell, int i, (double X, double W)[] xs, double y, double h)
    {
        var c = Cols[i];
        var brush = c.Key ? Theme.Amber : cell.Colour ?? Theme.Text;
        var (x, w) = (xs[i].X + 8, xs[i].W - 16);
        if (cell.Bars is { } bars)
        {
            const double lh = 18, lw = 58, vw = 146;
            var top = y + (h - bars.Count * lh) / 2;
            var (bx, bw) = (x + lw, Math.Max(30, w - lw - vw - 8));
            foreach (var b in bars)
            {
                g.Write(b.Label, Theme.Small, new(x, top, lw, lh), Theme.TextDim, this);
                if (b.Percent is { } p)
                {
                    Bar(g, bx, top + lh / 2, bw, p, b.Colour);
                    g.Write(b.Text, Theme.Small, new(bx + bw + 8, top, vw, lh), Theme.Text, this);
                }
                else g.Write(b.Text, Theme.Small, new(bx, top, w - lw, lh), b.Colour, this);
                top += lh;
            }
            return;
        }
        // A text cell runs on into an empty last column.
        if (i == Cols.Count - 2 && (Cols.Count > r.Cells.Length || r.Cells[i + 1] is null)) w += xs[i + 1].W;
        if (cell.Bar is { } percent) { Bar(g, x, y + h / 2, Math.Max(40, w), percent, Theme.Amber); return; }
        if (c.Key && r.Icon is not null)
        {
            g.Icon(r.Icon, x, cell.Sub is null ? y + h / 2 : y + 16, 17);
            var iw = Icons.WidthOf(r.Icon, 17) + 9;
            (x, w) = (x + iw, w - iw);
        }
        var align = c.Right ? TextAlignment.Right : TextAlignment.Left;
        if (cell.Wrap)
        {
            var th = Tall(cell, i, w);
            var ty = y + Math.Max(4, (h - th - (cell.Sub is null ? 0 : 18)) / 2);
            g.Write(cell.Text, FontOf(i), new(x, ty, w, th), brush, this, wrap: true);
            if (cell.Sub is not null) g.Write(cell.Sub, Theme.Small, new(x, ty + th, w, 18), Theme.TextDim, this, align);
        }
        else if (cell.Sub is { Length: > 0 })
        {
            g.Write(cell.Text, FontOf(i), new(x, y + 4, w, 22), brush, this, align);
            g.Write(cell.Sub, Theme.Small, new(x, y + 25, w, 18), Theme.TextDim, this, align);
        }
        else g.Write(cell.Text, FontOf(i), new(x, y, w, h), brush, this, align);
    }
}

/// <summary>A drawing that its page makes: a graph.</summary>
internal sealed class Drawn(double height, Action<DrawingContext, Drawn> paint) : FrameworkElement
{
    protected override Size MeasureOverride(Size room) => new(0, height);

    protected override void OnRender(DrawingContext g)
    {
        g.DrawRectangle(Theme.SlateDark, null, new(RenderSize));
        g.Frame(Theme.Line, new(RenderSize));
        paint(g, this);
    }
}

/// <summary>One of Roda's buttons, with a small picture before its words.</summary>
internal sealed class LookButton : Button
{
    private readonly TextBlock words = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly Image? picture;
    private string icon;

    public LookButton(string text, string icon = "", bool amber = false, double width = 0, bool view = false)
    {
        this.icon = icon;
        Theme.Ui.On(words);
        words.ClearValue(TextBlock.FontWeightProperty); // the button's own style sets it
        words.Text = text;
        var inside = new StackPanel { Orientation = Orientation.Horizontal };
        if (icon.Length > 0)
        {
            picture = Icons.Picture(icon, 16);
            picture.Margin = new(0, 0, 8, 0);
            inside.Children.Add(picture);
        }
        inside.Children.Add(words);
        (Content, MinHeight, MinWidth, Margin) = (inside, 32, width, new(0, 0, 10, 6));
        SetResourceReference(StyleProperty, view ? "RodaSegment" : "RodaButton");
        if (!view) Amber = amber;
    }

    public string Words { set => words.Text = value; }

    /// <summary>The one to press now.</summary>
    public bool Amber
    {
        set
        {
            SetResourceReference(StyleProperty, value ? "RodaButtonHot" : "RodaButton");
            Picture(icon, value ? Theme.Amber : Theme.Text);
        }
    }

    /// <summary>The one shown, of a set of views.</summary>
    public bool Chosen
    {
        set
        {
            Tag = value ? "sel" : null;
            Picture(icon, value ? Theme.Amber : Theme.TextDim);
        }
    }

    public void Picture(string kind, Brush brush)
    {
        icon = kind;
        if (picture is not null) picture.Source = Icons.Get(kind, brush);
    }

    /// <summary>Filled in the theme's red, for a button that stops what is running: it must be found at a glance.</summary>
    public bool Loud
    {
        set
        {
            Resources.Clear();
            if (!value) { ClearValue(ForegroundProperty); ClearValue(FontWeightProperty); return; }
            // Under the pointer and pressed it stays red, a little lighter and darker.
            foreach (var (key, more) in new[] { ("RodaBarRise", 0f), ("MenuHeaderButtonRaised", 0.05f), ("MenuHeaderButtonSunken", -0.05f) })
                Resources[key] = new SolidColorBrush(Color.Add(((SolidColorBrush)Theme.Bad).Color, Color.FromScRgb(0, more, more, more)));
            (Foreground, FontWeight) = (Theme.IsLight ? Brushes.White : Theme.SlateDark, FontWeights.SemiBold);
        }
    }
}

internal static class Make
{
    public static TextBlock Label(string text, bool dim = false, Face? font = null)
    {
        var l = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = dim ? Theme.TextDim : Theme.Text };
        (font ?? Theme.Ui).On(l);
        return l;
    }

    public static WrapPanel Flow(params UIElement[] inside)
    {
        var f = new WrapPanel();
        foreach (var i in inside) f.Children.Add(i);
        return f;
    }

    /// <summary>A small heading with its icon, over Roda's thin double line.</summary>
    public static FrameworkElement Heading(string icon, string text, Brush? brush = null)
    {
        var l = Label(text, font: Theme.UiBold);
        l.Foreground = brush ?? Theme.WhiteWarm;
        var picture = Icons.Picture(icon, 18);
        picture.Margin = new(0, 0, 8, 0);
        var all = new StackPanel();
        all.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { picture, l } });
        all.Children.Add(new Border { Height = 3, Margin = new(0, 4, 0, 0), BorderThickness = new(0, 1, 0, 1), BorderBrush = Theme.Line, SnapsToDevicePixels = true });
        AutomationProperties.SetHeadingLevel(l, AutomationHeadingLevel.Level2);
        return all;
    }

    public static DecoBorder Box(UIElement inside, Thickness padding, Brush? back = null) => new()
    {
        Child = inside, Padding = padding, CornerRadius = new(6), Background = back ?? Theme.SlateRise, BorderBrush = Theme.Line, BorderThickness = new(1),
    };

    public static void Show(this UIElement e, bool shown) => e.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
}

/// <summary>Two parts of a page side by side, or one under the other when there is no room.</summary>
internal sealed class Beside : Panel
{
    private const double Gap = 20;
    private readonly double rightW;

    public Beside(UIElement left, UIElement right, double rightW)
    {
        this.rightW = rightW;
        Children.Add(left);
        Children.Add(right);
    }

    private (Rect Left, Rect Right) Places(double w)
    {
        var (l, r) = (Children[0], Children[1]);
        if (w < 720) return (new(0, 0, w, l.DesiredSize.Height), new(0, l.DesiredSize.Height + 12, w, r.DesiredSize.Height));
        var rw = rightW > 0 ? rightW : Math.Floor((w - Gap) / 2);
        return (new(0, 0, w - rw - Gap, l.DesiredSize.Height), new(w - rw, 0, rw, r.DesiredSize.Height));
    }

    protected override Size MeasureOverride(Size room)
    {
        var (l, r) = Places(room.Width);
        Children[0].Measure(new(l.Width, double.PositiveInfinity));
        Children[1].Measure(new(r.Width, double.PositiveInfinity));
        (l, r) = Places(room.Width);
        return new(0, Math.Max(l.Bottom, r.Bottom));
    }

    protected override Size ArrangeOverride(Size size)
    {
        var (l, r) = Places(size.Width);
        Children[0].Arrange(l);
        Children[1].Arrange(r);
        return size;
    }
}

/// <summary>A scrolling page: its items one under another.</summary>
internal sealed class Page : ScrollViewer
{
    private readonly StackPanel items = new() { Margin = new(24, 16, 24, 4), MinWidth = 460 };

    public Page()
    {
        (Content, Background, Focusable) = (items, Theme.Slate, false);
        (VerticalScrollBarVisibility, HorizontalScrollBarVisibility) = (ScrollBarVisibility.Auto, ScrollBarVisibility.Disabled);
        this.Show(false);
    }

    public TextBlock? Status;
    public Action? Update_;

    public T Add<T>(T e, double gap = 12) where T : FrameworkElement
    {
        e.Margin = new(0, 0, 0, gap);
        items.Children.Add(e);
        return e;
    }

    public TextBlock Header(string title, string sub)
    {
        var h = Add(Make.Label(title, font: Theme.Head), 2);
        h.Foreground = Theme.WhiteWarm;
        AutomationProperties.SetHeadingLevel(h, AutomationHeadingLevel.Level1);
        return Add(Make.Label(sub, dim: true), 14);
    }

    public void Section(string icon, string text) => Add(Make.Heading(icon, text), 4);

    public void Facts(IEnumerable<(string Name, string Value)> facts, string icon, double gap, Func<(string Name, string Value), Brush?>? colour = null, int keyW = 150)
    {
        var g = new Table(new Col(W: keyW, Key: true), new Col());
        g.Set(facts.Select((f, i) => new Row(f.Name, new Cell(f.Value, colour?.Invoke(f))) { Icon = i == 0 ? icon : null }).ToList());
        Add(g, gap);
    }

    /// <summary>The last row of a page: the buttons, and what the last one did.</summary>
    public void Buttons(params LookButton[] buttons)
    {
        Status = Make.Label("", dim: true);
        (Status.Margin, Status.VerticalAlignment) = (new(4, 0, 0, 6), VerticalAlignment.Center);
        Add(Make.Flow([.. buttons, Status]), 8);
    }

    public void Say(string text, Brush? colour = null)
    {
        if (Status is not null) (Status.Text, Status.Foreground) = (text, colour ?? Theme.TextDim);
    }
}
