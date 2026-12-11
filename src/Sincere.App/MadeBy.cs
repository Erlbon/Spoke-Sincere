using System.Drawing.Drawing2D;

namespace Sincere.App;

/// <summary>The bottom row of About, as in Erlbon's other programs: "made by erlbon" on the left, the mark in the corner.</summary>
internal sealed class MadeBy : Canvas
{
    private const int MarkSize = 28;

    // art\erlbon\erlbon-solid-black.svg, in its 100 x 100 units: one outline.
    private static readonly float[] mark =
    [
        25, 6.7f, 75, 6.7f, 96.5f, 44, 91, 50, 96.5f, 56, 75, 93.3f, 63.5f, 93.3f,
        63.5f, 79.3f, 67, 79.3f, 80, 57, 63.5f, 57, 63.5f, 43, 80, 43, 67, 20.7f,
        56.5f, 20.7f, 56.5f, 93.3f, 43.5f, 93.3f, 43.5f, 20.7f, 33, 20.7f, 20, 43, 36.5f, 43,
        36.5f, 57, 20, 57, 33, 79.3f, 36.5f, 79.3f, 36.5f, 93.3f, 25, 93.3f, 0, 50,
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
        using var path = new GraphicsPath();
        var scale = MarkSize / 100f;
        path.AddPolygon(mark.Chunk(2).Select(p => new PointF(Place.X + p[0] * scale, Place.Y + p[1] * scale)).ToArray());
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
