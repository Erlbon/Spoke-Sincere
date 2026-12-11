using System.Drawing.Drawing2D;

namespace Sincere.App;

/// <summary>The bottom row of About, as in Erlbon's other programs: "made by erlbon" on the left, the mark in the corner.</summary>
internal sealed class MadeBy : Canvas
{
    private const int MarkSize = 28;

    // art\erlbon\erlbon-solid-black.svg, in its 100 x 100 units: the hexagon, then the E and the B, which are holes in it.
    private static readonly float[][] mark =
    [
        [96, 50, 73, 89.8f, 27, 89.8f, 4, 50, 27, 10.2f, 73, 10.2f],
        [30, 20, 47, 20, 47, 27, 34, 27, 29.5f, 35, 36, 46.5f, 47, 46.5f, 47, 53.5f, 36, 53.5f, 29.5f, 65, 34, 73, 47, 73, 47, 80, 30, 80, 21.5f, 65, 30, 50, 21.5f, 35],
        [53, 20, 70, 20, 78.5f, 35, 70, 50, 78.5f, 65, 70, 80, 53, 80],
        [59, 27, 66, 27, 70.5f, 35, 64, 46.5f, 59, 46.5f],
        [59, 53.5f, 64, 53.5f, 70.5f, 65, 66, 73, 59, 73],
    ];

    private readonly Label text = Make.Label("made by erlbon");

    public MadeBy(Action open)
    {
        (Dock, Height, BackColor, AccessibleName) = (DockStyle.Bottom, 44, Theme.Slate, "Made by erlbon");
        (text.ForeColor, text.Location, text.Cursor) = (Theme.Amber, new(24, 12), Cursors.Hand);
        Controls.Add(text);
        text.Click += (_, _) => open();
        MouseClick += (_, e) => { if (Place.Contains(e.Location)) open(); };
        MouseMove += (_, e) => Cursor = Place.Contains(e.Location) ? Cursors.Hand : Cursors.Default;
    }

    private Rectangle Place => new(Width - 24 - MarkSize, (Height - MarkSize) / 2, MarkSize, MarkSize);

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var line = new Pen(Theme.Line, 1);
        e.Graphics.DrawLine(line, 0, 0, Width, 0);
        using var path = new GraphicsPath(FillMode.Alternate);
        var scale = MarkSize / 100f;
        foreach (var figure in mark)
            path.AddPolygon(figure.Chunk(2).Select(p => new PointF(Place.X + p[0] * scale, Place.Y + p[1] * scale)).ToArray());
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        // The mark has two forms only: black on light, white on dark.
        e.Graphics.FillPath(Theme.IsLight ? Brushes.Black : Brushes.White, path);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        Invalidate();
    }
}
