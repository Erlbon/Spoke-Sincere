namespace Sincere.App;

/// <summary>
/// The top of About, as an entry in a dictionary: the word, where it comes from, what it means, and what the program is.
/// Every new Spoke's About is made this way; docs\SPOKE-TEMPLATE.md says how.
/// </summary>
internal sealed class AboutEntry : Canvas
{
    private const int IconSize = 48, Number = 30, Measure = 600;

    private static readonly Font wordFont = new("Georgia", 28, FontStyle.Bold), originFont = new("Georgia", 11.5f, FontStyle.Italic),
        meaningFont = new("Georgia", 12.5f), numberFont = new("Georgia", 12.5f, FontStyle.Bold);

    private const TextFormatFlags One = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine,
        Many = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak;

    private readonly string word, origin;
    private readonly string[] meanings;
    private readonly Bitmap icon = WindowIcon.Picture(Theme.IsLight, IconSize);

    /// <param name="word">With a raised dot between its syllables.</param>
    public AboutEntry(string word, string origin, params string[] meanings)
    {
        (this.word, this.origin, this.meanings) = (word, origin, meanings);
        BackColor = Theme.Slate;
        (AccessibleRole, AccessibleName) = (AccessibleRole.StaticText, $"{word.Replace("·", "")}, {origin}. {string.Join(" ", meanings)}");
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        Height = Lay(null);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Lay(e.Graphics);
    }

    /// <summary>Draws the entry, or only measures it. Gives its height.</summary>
    private int Lay(Graphics? g)
    {
        var y = 8;
        g?.DrawImage(icon, Width - IconSize, y, IconSize, IconSize);
        int Line(string text, Font font, Color colour, int x, int top, int width, TextFormatFlags flags)
        {
            var h = TextRenderer.MeasureText(text, font, new Size(width, 10000), flags).Height;
            if (g is not null) TextRenderer.DrawText(g, text, font, new Rectangle(x, top, width, h), colour, flags);
            return h;
        }
        y += Line(word, wordFont, Theme.WhiteWarm, 0, y, Width - IconSize - 16, One);
        y += 2 + Line(origin, originFont, Theme.TextDim, 0, y + 2, Width - IconSize - 16, One);
        y += 22;
        for (var i = 0; i < meanings.Length; i++)
        {
            Line($"{i + 1}", numberFont, Theme.WhiteWarm, 0, y, Number, One);
            y += 10 + Line(meanings[i], meaningFont, Theme.Text, Number, y, Math.Clamp(Width - Number, 100, Measure), Many);
        }
        return y;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) icon.Dispose();
        base.Dispose(disposing);
    }
}

/// <summary>Quiet text with links in it: what stands between [ and ] opens the page of that name.</summary>
internal sealed class LinkText : LinkLabel
{
    public LinkText(string text, Action<string, string> open, params (string Name, string Page)[] pages)
    {
        (AutoSize, UseMnemonic, BackColor, Font, ForeColor) = (true, false, Color.Transparent, Theme.Ui, Theme.TextDim);
        (LinkColor, VisitedLinkColor, ActiveLinkColor, LinkBehavior) = (Theme.Amber, Theme.Amber, Theme.WhiteWarm, LinkBehavior.HoverUnderline);
        Text = text.Replace("[", "").Replace("]", "");
        Links.Clear();
        for (int at = 0, taken = 0; (at = text.IndexOf('[', at)) >= 0; at++, taken += 2)
        {
            var name = text[(at + 1)..text.IndexOf(']', at)];
            Links.Add(at - taken, name.Length, pages.First(p => p.Name == name));
        }
        LinkClicked += (_, e) => { if (e.Link?.LinkData is ValueTuple<string, string> p) open(p.Item1, p.Item2); };
    }
}
