using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Sincere.Engine;

namespace Sincere.App;

// Ianitor's look, ported measure for measure from IanitorTheme.ps1, IanitorCommon.ps1 and ianitor-hardware.ps1. The
// design is its author's: keep it as it is there, and make anything new in the same way.

/// <summary>The colours of one theme. Dark and Light are Ianitor's; the others are from Roda's theme files.</summary>
internal sealed class Palette(params int[] c)
{
    public Color this[int i] => Color.FromArgb(unchecked((int)0xFF000000) | c[i]);
}

/// <summary>The theme picked in Roda's settings. It changes colours only: the look is Ianitor's in all of them.</summary>
internal static class Theme
{
    private static readonly Dictionary<RodaTheme, Palette> palettes = new()
    {
        [RodaTheme.Dark] = new(0x171C27, 0x121722, 0x1E2535, 0x2A3344, 0x313B4F, 0xE8A33D, 0xFFF6E2, 0xE6E9EF, 0x8A93A3, 0x5A6678, 0x7FB98A, 0xE8A33D, 0xD9776B),
        [RodaTheme.Light] = new(0xFFFFFF, 0xEEF0F5, 0xF5F6FA, 0xECDFBD, 0xD9DDE7, 0x8A6410, 0x12161F, 0x1D2330, 0x636B7D, 0x9AA1B0, 0x2E7D46, 0x8A6410, 0xB3382C),
        [RodaTheme.Glass] = new(0x1C212C, 0x14171F, 0x262C3A, 0x303848, 0x4A5468, 0xD4A94F, 0xF4F6FA, 0xF4F6FA, 0xB8C0D0, 0x8A94A8, 0x7FB98A, 0xE8A33D, 0xD9776B),
        [RodaTheme.MetalLight] = new(0xF0F1F3, 0xD9DCE1, 0xE9EBEE, 0xC9D3DF, 0x8E949C, 0x3C5F86, 0x1D2330, 0x1D2330, 0x5A616C, 0x8E949C, 0x26703D, 0x7A570C, 0xA83226),
        [RodaTheme.MetalDark] = new(0x2C3036, 0x24282D, 0x3A3F46, 0x4A5058, 0x5D636C, 0x8FB4DE, 0xE8EAEE, 0xE8EAEE, 0xA9AFB8, 0x7A828D, 0x7FB98A, 0xE8A33D, 0xE58B7F),
    };

    private static readonly string settings = Environment.GetEnvironmentVariable("SINCERE_RODA_SETTINGS") is { Length: > 0 } test ? test
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Roda", "settings.json");

    private static DateTime readAt;

    public static RodaTheme Current { get; private set; } = Read() ?? RodaTheme.Dark;

    private static Palette P => palettes[Current];

    public static bool IsLight => Current is RodaTheme.Light or RodaTheme.MetalLight;

    public static Color Slate => P[0];
    public static Color SlateDark => P[1];
    public static Color SlateRise => P[2];
    public static Color SlateSel => P[3];
    public static Color Line => P[4];
    public static Color Amber => P[5];
    public static Color WhiteWarm => P[6];
    public static Color Text => P[7];
    public static Color TextDim => P[8];
    public static Color TextFaint => P[9];
    public static Color Good => P[10];
    public static Color Warn => P[11];
    public static Color Bad => P[12];

    /// <summary>True when Roda's theme has changed since the last look. A file that is being written is read next time.</summary>
    public static bool Changed()
    {
        if (Read() is not { } now || now == Current) return false;
        Current = now;
        return true;
    }

    /// <summary>Null when nothing new can be said.</summary>
    private static RodaTheme? Read()
    {
        if (Environment.GetEnvironmentVariable("IANITOR_THEME") is { Length: > 0 } wanted) return RodaThemes.Named(wanted);
        try
        {
            if (!File.Exists(settings)) return RodaTheme.Dark;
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

    public static readonly Font Ui = new("Calibri", 11), UiBold = new("Calibri", 11, FontStyle.Bold), Head = new("Calibri", 15, FontStyle.Bold), Small = new("Calibri", 9.5f),
        Credit = new("Calibri", 9), Mono = new("Consolas", 10.5f);

    /// <summary>Green, amber or red for each part: processors and graphics run hotter than disks and memory.</summary>
    public static Color Temp(string kind, double? celsius)
    {
        if (celsius is not { } c) return TextDim;
        var (warn, bad) = kind switch { "storage" => (60, 70), "memory" or "board" => (70, 85), "battery" => (50, 60), _ => (80, 90) };
        return c >= bad ? Bad : c >= warn ? Warn : Good;
    }
}

/// <summary>Ianitor's line drawings, on a 24 by 24 field.</summary>
internal static class Icons
{
    private static readonly Dictionary<(string, int, int), Image> made = [];

    public static Image Get(string kind, int size = 18, Color? colour = null)
    {
        var c = colour ?? Theme.Amber;
        return made.TryGetValue((kind, size, c.ToArgb()), out var i) ? i : made[(kind, size, c.ToArgb())] = Draw(kind, size, c);
    }

    /// <summary>A disk's kind in a rounded box ("NVMe", "USB"), as Generalmajor's disk cards have it.</summary>
    private static Bitmap Badge(string text, Color colour)
    {
        var bmp = new Bitmap(BadgeWidth, 22);
        using var g = Graphics.FromImage(bmp);
        (g.SmoothingMode, g.TextRenderingHint) = (SmoothingMode.AntiAlias, System.Drawing.Text.TextRenderingHint.AntiAliasGridFit);
        var r = new RectangleF(1, 1, BadgeWidth - 2, 20);
        using var path = new GraphicsPath();
        path.AddArc(r.X, r.Y, 6, 6, 180, 90);
        path.AddArc(r.Right - 6, r.Y, 6, 6, 270, 90);
        path.AddArc(r.Right - 6, r.Bottom - 6, 6, 6, 0, 90);
        path.AddArc(r.X, r.Bottom - 6, 6, 6, 90, 90);
        path.CloseFigure();
        using var pen = new Pen(colour, 1.5f);
        g.DrawPath(pen, path);
        using var f = new Font("Segoe UI", 9, FontStyle.Bold);
        using var b = new SolidBrush(colour);
        using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString(text, f, b, r, sf);
        return bmp;
    }

    public const int BadgeWidth = 52;

    public static bool IsBadge(string kind) => kind.StartsWith("badge:", StringComparison.Ordinal);

    private static Bitmap Draw(string kind, int size, Color colour)
    {
        if (IsBadge(kind)) return Badge(kind["badge:".Length..], colour);
        var bmp = new Bitmap(size, size);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.ScaleTransform(size / 24f, size / 24f);
        using var p = new Pen(colour, 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        void L(float a, float b, float c, float d) => g.DrawLine(p, a, b, c, d);
        void R(float x, float y, float w, float h) => g.DrawRectangle(p, x, y, w, h);
        void E(float x, float y, float w, float h) => g.DrawEllipse(p, x, y, w, h);
        switch (kind)
        {
            case "summary": R(3, 3, 7, 7); R(3, 14, 7, 7); R(14, 3, 7, 7); R(14, 14, 7, 7); break;
            case "windows": R(3, 4, 18, 16); L(3, 8, 21, 8); L(6.5f, 6, 7.5f, 6); L(9.5f, 6, 10.5f, 6); break;
            case "network": R(9, 2, 6, 5); R(2, 17, 6, 5); R(16, 17, 6, 5); L(12, 7, 12, 12); L(5, 12, 19, 12); L(5, 12, 5, 17); L(19, 12, 19, 17); break;
            case "save": R(4, 4, 16, 16); R(8, 4, 8, 5); R(7, 13, 10, 7); break;
            case "copy": R(8, 8, 12, 13); L(4, 16, 4, 3); L(4, 3, 15, 3); break;
            case "refresh": g.DrawArc(p, 4, 4, 16, 16, 30, 290); L(20, 6, 20.5f, 11); L(20.5f, 11, 15.5f, 10.5f); break;
            case "shield": g.DrawPolygon(p, [new(12, 2.5f), new(20, 5.5f), new(19, 13), new(12, 21.5f), new(5, 13), new PointF(4, 5.5f)]); L(8.5f, 12, 11, 14.5f); L(11, 14.5f, 15.5f, 9.5f); break;
            case "key": E(3, 8, 8, 8); L(11, 12, 21, 12); L(18, 12, 18, 16); L(21, 12, 21, 15); break;
            case "ban": E(3, 3, 18, 18); L(6, 6, 18, 18); break;
            case "cpu":
                R(6, 6, 12, 12); R(9.5f, 9.5f, 5, 5);
                foreach (var v in new[] { 9, 15 }) { L(v, 2, v, 6); L(v, 18, v, 22); L(2, v, 6, v); L(18, v, 22, v); }
                break;
            case "board": R(3, 3, 18, 18); R(7, 7, 5, 5); L(15, 7, 17, 7); L(15, 10, 17, 10); L(7, 16, 17, 16); L(12, 12, 12, 16); L(17, 12, 17, 16); break;
            case "memory":
                R(2, 7, 20, 9);
                foreach (var v in new[] { 6, 10, 14, 18 }) L(v, 10, v, 13);
                foreach (var v in new[] { 5, 9, 15, 19 }) L(v, 16, v, 19);
                break;
            case "gpu": R(2, 4, 20, 13); L(8, 21, 16, 21); L(12, 17, 12, 21); break;
            case "storage": E(4, 3, 16, 6); L(4, 6, 4, 18); L(20, 6, 20, 18); g.DrawArc(p, 4, 15, 16, 6, 0, 180); g.DrawArc(p, 4, 9, 16, 6, 0, 180); break;
            case "temp": R(10, 2, 4, 12); E(8, 13, 8, 8); L(12, 8, 12, 16); break;
            case "fan": E(10, 10, 4, 4); E(10.5f, 2, 5, 8); E(14, 10.5f, 8, 5); E(8.5f, 14, 5, 8); E(2, 8.5f, 8, 5); break;
            case "battery": R(2, 7, 18, 10); R(20, 10, 2, 4); L(6, 10, 6, 14); L(10, 10, 10, 14); break;
            case "flame": g.DrawClosedCurve(p, [new(12, 22), new(6, 17), new(7, 10), new(10, 12), new(11, 6), new(14, 2), new(15, 9), new(18, 12), new PointF(18, 17)], 0.4f, FillMode.Alternate); break;
            // new in Sincere
            case "graph": L(3, 3, 3, 21); L(3, 21, 21, 21); g.DrawLines(p, [new(6, 16), new(10, 10), new(14, 13), new PointF(20, 5)]); break;
            case "pulse": g.DrawLines(p, [new(2, 12), new(7, 12), new(10, 5), new(14, 19), new(17, 12), new PointF(22, 12)]); break;
            case "info": E(3, 3, 18, 18); L(12, 11, 12, 17); L(12, 7, 12, 7.2f); break;
            case "send": R(3, 5, 18, 13); g.DrawLines(p, [new(3, 6), new(12, 13), new PointF(21, 6)]); break;
            case "gear":
                E(8.5f, 8.5f, 7, 7); E(5, 5, 14, 14);
                for (var a = 0; a < 8; a++)
                {
                    var (x, y) = ((float)Math.Cos(a * Math.PI / 4), (float)Math.Sin(a * Math.PI / 4));
                    L(12 + 7 * x, 12 + 7 * y, 12 + 10 * x, 12 + 10 * y);
                }
                break;
            case "compare": R(3, 4, 7, 16); R(14, 4, 7, 16); break;
            default: R(4, 4, 16, 16); break;
        }
        return bmp;
    }
}

internal sealed record Col(string? Head = null, int W = 0, bool Right = false, bool Key = false, bool Mono = false, int DropBelow = 0);

internal sealed record BarLine(string Label, double? Percent, string Text, Color Colour);

internal sealed record Cell(string? Text, Color? Colour = null, string? Sub = null, double? Bar = null, IReadOnlyList<BarLine>? Bars = null, bool Wrap = false)
{
    public static implicit operator Cell(string? text) => new(text);
}

internal sealed class Row(params Cell?[] cells)
{
    public Cell?[] Cells = cells;
    public bool Group, Note;
    public string? Icon, Nav;
    public int H, Base = 30;
    public Action? Click;
}

/// <summary>The painted table: one control draws all its rows, lines, icons and bars.</summary>
internal sealed class Grid : Panel
{
    private const TextFormatFlags Flat = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
    internal const TextFormatFlags Left_ = Flat | TextFormatFlags.Left, Right_ = Flat | TextFormatFlags.Right;
    private const TextFormatFlags Wrapped = TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix;

    public IReadOnlyList<Col> Cols;
    public readonly int RowH;

    public Grid(int rowH, params Col[] cols)
    {
        (RowH, Cols, BackColor, DoubleBuffered, Height) = (rowH, cols, Theme.Slate, true, 10);
        Resize += (_, _) => Invalidate();
        MouseClick += (_, e) =>
        {
            if (At(e.Y) is not { } r) return;
            if (r.Click is not null) r.Click();
            else if (r.Nav is not null) (FindForm() as MainForm)?.ShowPage(r.Nav);
        };
        MouseMove += (_, e) => Cursor = At(e.Y) is { } r && (r.Nav ?? (object?)r.Click) is not null ? Cursors.Hand : Cursors.Default;
    }

    public Grid(params Col[] cols) : this(30, cols) { }

    public IReadOnlyList<Row> Rows { get; private set; } = [];

    private bool HasHead => Cols.Any(c => c.Head is not null);

    private int HeightOf(Row r) => r.H > 0 ? r.H : RowH;

    /// <summary>True when the table's height changed, so that the page must be laid out again.</summary>
    public bool Set(IReadOnlyList<Row> rows)
    {
        Rows = rows;
        // A painted table is silent to a screen reader; this is what it reads.
        AccessibleName = string.Join("\n", rows.Select(r => string.Join(" ", r.Cells.Where(c => c is not null).Select(c => c!.Text + " " + c.Sub + string.Concat((c.Bars ?? []).Select(b => $" {b.Label} {b.Text}"))))));
        Invalidate();
        return Wrap();
    }

    /// <summary>Rows with a wrapping cell get the height their text needs at this width.</summary>
    public bool Wrap()
    {
        if (Width > 0)
        {
            var xs = Columns(Width);
            foreach (var r in Rows.Where(r => !r.Group && !r.Note))
            {
                var need = 0;
                for (var i = 0; i < Math.Min(Cols.Count, r.Cells.Length); i++)
                    if (r.Cells[i] is { Wrap: true } c && xs[i].W > 0)
                        need = Math.Max(need, Tall(c.Text, FontOf(i), Math.Max(40, xs[i].W - 16)) + 10 + (c.Sub is null ? 0 : 18));
                if (need > 0) r.H = Math.Max(r.Base, need);
            }
        }
        var h = (HasHead ? 26 : 0) + Rows.Sum(HeightOf) + 2;
        if (h == Height) return false;
        Height = h;
        return true;
    }

    private static int Tall(string? text, Font font, int width) => TextRenderer.MeasureText(text, font, new Size(width, 10000), Wrapped).Height;

    private Font FontOf(int column) => Cols[column].Mono ? Theme.Mono : Theme.Ui;

    private Row? At(int y)
    {
        var top = HasHead ? 26 : 0;
        foreach (var r in Rows)
        {
            if (y >= top && y < top + HeightOf(r)) return r;
            top += HeightOf(r);
        }
        return null;
    }

    private (int X, int W)[] Columns(int width)
    {
        bool Dropped(Col c) => c.DropBelow > 0 && width < c.DropBelow;
        var flexible = Cols.Count(c => c.W == 0);
        var share = flexible == 0 ? 0 : Math.Max(60, (width - Cols.Where(c => !Dropped(c)).Sum(c => c.W)) / flexible);
        var x = 0;
        return Cols.Select(c => { var w = Dropped(c) ? 0 : c.W > 0 ? c.W : share; x += w; return (x - w, w); }).ToArray();
    }

    private static void Write(Graphics g, string? text, Font font, Rectangle r, Color colour, TextFormatFlags flags) => TextRenderer.DrawText(g, text, font, r, colour, flags);

    private static void Bar(Graphics g, Pen pen, int x, int y, int w, double percent, Color colour)
    {
        using var back = new SolidBrush(Theme.SlateDark);
        g.FillRectangle(back, x, y, w, 9);
        g.DrawRectangle(pen, x, y, w, 9);
        var fill = (int)(Math.Clamp(percent, 0, 100) / 100 * (w - 2));
        if (fill <= 0) return;
        using var b = new SolidBrush(colour);
        g.FillRectangle(b, x + 1, y + 1, fill, 8);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        var W = ClientSize.Width;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var xs = Columns(W);
        using var pen = new Pen(Theme.Line, 1);
        var y = 0;
        if (HasHead)
        {
            for (var i = 0; i < Cols.Count; i++)
                if (xs[i].W > 0 && Cols[i].Head is { Length: > 0 } head)
                    Write(g, head, Theme.Small, new(xs[i].X + 8, 0, xs[i].W - 16, 26), Theme.TextDim, Cols[i].Right ? Right_ : Left_);
            g.DrawLine(pen, 0, 25, W, 25);
            y = 26;
        }
        foreach (var r in Rows)
        {
            var h = HeightOf(r);
            if (r.Group)
            {
                using (var b = new SolidBrush(Theme.SlateDark)) g.FillRectangle(b, 0, y, W, h);
                var tx = 10;
                if (r.Icon is not null) 
                {
                    var i = Icons.Get(r.Icon, 16);
                    g.DrawImage(i, 10, y + (h - i.Height) / 2, i.Width, i.Height);
                    tx = i.Width + 18;
                }
                Write(g, r.Cells[0]?.Text, Theme.UiBold, new(tx, y, W - tx - 8, h), Theme.WhiteWarm, Left_);
                y += h;
                continue;
            }
            if (r.Note) Write(g, r.Cells[0]?.Text, Theme.Ui, new(8, y, W - 16, h), Theme.TextDim, Left_);
            else
                for (var i = 0; i < Math.Min(Cols.Count, r.Cells.Length); i++)
                    if (r.Cells[i] is { } cell && xs[i].W > 0) PaintCell(g, pen, r, cell, i, xs, y, h);
            g.DrawLine(pen, 0, y + h - 1, W, y + h - 1);
            y += h;
        }
    }

    private void PaintCell(Graphics g, Pen pen, Row r, Cell cell, int i, (int X, int W)[] xs, int y, int h)
    {
        var c = Cols[i];
        var colour = c.Key ? Theme.Amber : cell.Colour ?? Theme.Text;
        var (x, w) = (xs[i].X + 8, xs[i].W - 16);
        if (cell.Bars is { } bars)
        {
            const int lh = 18, lw = 58, vw = 160;
            var top = y + (h - bars.Count * lh) / 2;
            var (bx, bw) = (x + lw, Math.Max(30, w - lw - vw - 8));
            foreach (var b in bars)
            {
                Write(g, b.Label, Theme.Small, new(x, top, lw, lh), Theme.TextDim, Left_);
                if (b.Percent is { } p)
                {
                    Bar(g, pen, bx, top + (lh - 9) / 2, bw, p, b.Colour);
                    Write(g, b.Text, Theme.Small, new(bx + bw + 8, top, vw, lh), Theme.Text, Left_);
                }
                else Write(g, b.Text, Theme.Small, new(bx, top, w - lw, lh), b.Colour, Left_);
                top += lh;
            }
            return;
        }
        // A text cell runs on into an empty last column.
        if (i == Cols.Count - 2 && (Cols.Count > r.Cells.Length || r.Cells[i + 1] is null)) w += xs[i + 1].W;
        if (cell.Bar is { } percent) { Bar(g, pen, x, y + (h - 9) / 2, Math.Max(40, w), percent, Theme.Amber); return; }
        if (c.Key && r.Icon is not null)
        {
            var image = Icons.Get(r.Icon, 17);
            g.DrawImage(image, x, y + (cell.Sub is not null ? 8 : (h - image.Height) / 2), image.Width, image.Height);
            (x, w) = (x + image.Width + 9, w - image.Width - 9);
        }
        var flags = c.Right ? Right_ : Left_;
        if (cell.Wrap)
        {
            var th = Tall(cell.Text, FontOf(i), w);
            var ty = y + Math.Max(4, (h - th - (cell.Sub is null ? 0 : 18)) / 2);
            Write(g, cell.Text, FontOf(i), new(x, ty, w, th), colour, Wrapped);
            if (cell.Sub is not null) Write(g, cell.Sub, Theme.Small, new(x, ty + th, w, 18), Theme.TextDim, flags);
        }
        else if (cell.Sub is { Length: > 0 })
        {
            Write(g, cell.Text, FontOf(i), new(x, y + 4, w, 22), colour, flags);
            Write(g, cell.Sub, Theme.Small, new(x, y + 24, w, 18), Theme.TextDim, flags);
        }
        else Write(g, cell.Text, FontOf(i), new(x, y, w, h), colour, flags);
    }
}

/// <summary>A panel that does not flicker.</summary>
internal class Canvas : Panel
{
    public Canvas() => DoubleBuffered = true;
}

/// <summary>A side bar entry.</summary>
internal sealed class NavButton : Button
{
    protected override bool ShowFocusCues => false;

    public override void NotifyDefault(bool value) => base.NotifyDefault(false);

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (!Focused || !base.ShowFocusCues) return;
        using var p = new Pen(Theme.Line, 1);
        e.Graphics.DrawRectangle(p, 4, 1, Width - 7, Height - 3);
    }
}

/// <summary>Ianitor's button: flat, 8 px round corners; with no edge, and faint, while it is off.</summary>
internal sealed class RoundButton : Button
{
    private readonly string icon;

    /// <summary>WinForms' white box is not part of the design; the keyboard's place shows in the button's own edge.</summary>
    protected override bool ShowFocusCues => false;

    public override void NotifyDefault(bool value) => base.NotifyDefault(false);

    public RoundButton(string text, string icon = "", bool amber = false, int width = 0)
    {
        this.icon = icon;
        Text = text;
        Font = Theme.Ui;
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        FlatAppearance.MouseOverBackColor = Theme.SlateSel;
        FlatAppearance.MouseDownBackColor = Theme.SlateDark;
        UseVisualStyleBackColor = false;
        BackColor = Theme.SlateRise;
        Margin = new(0, 0, 10, 0);
        if (icon.Length > 0)
        {
            ImageAlign = ContentAlignment.MiddleLeft;
            TextImageRelation = TextImageRelation.ImageBeforeText;
            Padding = new(6, 0, 4, 0);
        }
        Size = new(width > 0 ? width : Math.Max(110, TextRenderer.MeasureText(text, Theme.Ui).Width + 46), 32);
        Amber = amber;
    }

    public bool Amber
    {
        get;
        set
        {
            field = value;
            ForeColor = value ? Theme.Amber : Theme.Text;
            if (icon.Length > 0) Image = Icons.Get(icon, 16, ForeColor);
            Invalidate();
        }
    }

    /// <summary>Filled in the theme's red, for a button that stops what is running: it must be found at a glance.</summary>
    public bool Loud
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            (Font, BackColor, ForeColor) = value ? (Theme.UiBold, Theme.Bad, Theme.IsLight ? Color.White : Theme.SlateDark) : (Theme.Ui, Theme.SlateRise, Theme.Text);
            (FlatAppearance.MouseOverBackColor, FlatAppearance.MouseDownBackColor) = value ? (ControlPaint.Light(Theme.Bad, 0.3f), ControlPaint.Dark(Theme.Bad, 0.05f)) : (Theme.SlateSel, Theme.SlateDark);
            Invalidate();
        }
    }

    internal static GraphicsPath Round(float x, float y, float w, float h)
    {
        var p = new GraphicsPath();
        var d = Math.Min(16, Math.Min(w, h));
        p.AddArc(x, y, d, d, 180, 90);
        p.AddArc(x + w - d, y, d, d, 270, 90);
        p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        p.AddArc(x, y + h - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        if (Width < 4 || Height < 4) return;
        using var path = Round(0, 0, Width, Height);
        var old = Region;
        Region = new(path);
        old?.Dispose();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        if (!Enabled) { PaintOff(g); return; }
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var pen = new Pen(Focused && base.ShowFocusCues ? Theme.Text : Loud ? Theme.Bad : Amber ? Theme.Amber : Theme.Line, 1);
        using var path = Round(0.5f, 0.5f, Width - 1, Height - 1);
        g.DrawPath(pen, path);
    }

    /// <summary>WinForms' own greyed text is nearly invisible on slate.</summary>
    private void PaintOff(Graphics g)
    {
        using (var b = new SolidBrush(BackColor)) g.FillRectangle(b, ClientRectangle);
        var r = new Rectangle(Padding.Left + 3, Padding.Top + 2, Width - Padding.Left - 5, Height - Padding.Vertical - 4);
        var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine;
        if (Image is { } i)
        {
            var m = new ColorMatrix { Matrix33 = 0.35f };
            for (var a = 0; a < 3; a++) for (var c = 0; c < 3; c++) m[a, c] = 0.33f;
            using var ia = new ImageAttributes();
            ia.SetColorMatrix(m);
            g.DrawImage(i, new Rectangle(r.Left, r.Top + (r.Height - i.Height) / 2, i.Width, i.Height), 0, 0, i.Width, i.Height, GraphicsUnit.Pixel, ia);
            r = new(r.Left + i.Width + 4, r.Top, r.Width - i.Width - 4, r.Height);
        }
        else flags |= TextFormatFlags.HorizontalCenter;
        TextRenderer.DrawText(g, Text, Font, r, Theme.TextFaint, flags);
    }
}

internal static class Make
{
    public static Label Label(string text, bool dim = false, bool heading = false) => new()
    {
        Text = text, UseMnemonic = false, AutoSize = true, BackColor = Color.Transparent, Font = heading ? Theme.UiBold : Theme.Ui,
        ForeColor = dim ? Theme.TextDim : heading ? Theme.WhiteWarm : Theme.Text,
    };

    public static Label Credit(string text)
    {
        var l = Label(text, dim: true);
        l.Font = Theme.Credit;
        return l;
    }

    public static FlowLayoutPanel Flow(Color back, bool wrap, params Control[] inside)
    {
        var f = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = wrap, BackColor = back };
        f.Controls.AddRange(inside);
        return f;
    }

    /// <summary>A small heading with its icon.</summary>
    public static FlowLayoutPanel Heading(string icon, string text, Color back, Color? colour = null)
    {
        var l = Label(text, heading: true);
        if (colour is { } c) l.ForeColor = c;
        l.Margin = new(0, 2, 0, 0);
        return Flow(back, false, new PictureBox { Size = new(18, 18), Image = Icons.Get(icon), Margin = new(0, 3, 8, 0) }, l);
    }
}

/// <summary>A scrolling page: its items one under another, or two side by side when there is room.</summary>
internal sealed class Page : Panel
{
    private readonly List<(Control Left, int Gap, bool Wide, Control? Right, int RightW)> items = [];
    private bool busy;

    public Page(string name)
    {
        (Name, Dock, AutoScroll, BackColor, Visible) = (name, DockStyle.Fill, true, Theme.Slate, false);
        Resize += (_, _) => Arrange();
    }

    public Label? Status;
    public Action? Update_;

    public T Add<T>(T c, int gap = 12, bool wide = true, Control? right = null, int rightW = 0) where T : Control
    {
        items.Add((c, gap, wide, right, rightW));
        Controls.Add(c);
        if (right is not null) Controls.Add(right);
        return c;
    }

    public Label Header(string title, string sub)
    {
        var h = Make.Label(title);
        (h.Font, h.ForeColor) = (Theme.Head, Theme.WhiteWarm);
        Add(h, 2);
        return Add(Make.Label(sub, dim: true), 14);
    }

    public void Section(string icon, string text) => Add(Make.Heading(icon, text, Theme.Slate), 6, wide: false);

    public Grid Facts(IEnumerable<(string Name, string Value)> facts, string icon, int gap, Func<(string Name, string Value), Color?>? colour = null, int keyW = 150)
    {
        var g = new Grid(new Col(W: keyW, Key: true), new Col());
        g.Set(facts.Select((f, i) => new Row(f.Name, new Cell(f.Value, colour?.Invoke(f))) { Icon = i == 0 ? icon : null }).ToList());
        return Add(g, gap);
    }

    /// <summary>The last row of a page: a thin line, the buttons, and what the last one did.</summary>
    public void Buttons(params RoundButton[] buttons)
    {
        Add(new Panel { Height = 1, BackColor = Theme.Line }, 12);
        Status = Make.Label("", dim: true);
        Status.Margin = new(4, 7, 0, 0);
        Add(Make.Flow(Theme.Slate, true, [.. buttons, Status]), 10);
    }

    public void Say(string text, Color? colour = null)
    {
        if (Status is null) return;
        (Status.Text, Status.ForeColor) = (text, colour ?? Theme.TextDim);
        Arrange();
    }

    private static void SetWidth(Control c, int w)
    {
        if (c is Label or FlowLayoutPanel) c.MaximumSize = new(w, 0);
        else c.Width = w;
        if (c is Grid g) g.Wrap();
    }

    public void Arrange()
    {
        if (!Visible || busy) return;
        busy = true;
        // Twice when the first time made the scroll bar come or go, and so changed the width.
        for (var i = 0; i < 2; i++)
        {
            var before = ClientSize.Width;
            ArrangeOnce();
            if (ClientSize.Width == before) break;
        }
        busy = false;
    }

    private void ArrangeOnce()
    {
        var W = Math.Max(460, ClientSize.Width - 48);
        var (x, y) = (24 + AutoScrollPosition.X, 16 + AutoScrollPosition.Y);
        foreach (var (c, gap, wide, r, rightW) in items)
        {
            if (!c.Visible) continue;
            if (r is null)
            {
                if (wide) SetWidth(c, W);
                c.Location = new(x, y);
                y += (c is FlowLayoutPanel ? c.GetPreferredSize(new(W, 0)).Height : c.Height) + gap;
            }
            else if (W >= 720)
            {
                var rw = rightW > 0 ? rightW : (W - 20) / 2;
                SetWidth(c, W - rw - 20);
                SetWidth(r, rw);
                c.Location = new(x, y);
                r.Location = new(x + W - rw, y);
                y += Math.Max(c.Height, r.Height) + gap;
            }
            else
            {
                SetWidth(c, W);
                SetWidth(r, W);
                c.Location = new(x, y);
                y += c.Height + 12;
                r.Location = new(x, y);
                y += r.Height + gap;
            }
        }
    }

    public void Wheel(int delta) => AutoScrollPosition = new(0, Math.Max(0, -AutoScrollPosition.Y - delta));
}
