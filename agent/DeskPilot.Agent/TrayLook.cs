#if WINDOWS
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DeskPilot.Agent;

/// <summary>The phone app's Midnight colours.</summary>
static class Theme
{
    public static readonly Color Background = Color.FromArgb(13, 16, 23);
    public static readonly Color Card = Color.FromArgb(22, 27, 36);
    public static readonly Color Raised = Color.FromArgb(32, 39, 52);
    public static readonly Color Border = Color.FromArgb(38, 45, 58);
    public static readonly Color Text = Color.FromArgb(232, 236, 244);
    public static readonly Color Muted = Color.FromArgb(138, 147, 166);
    public static readonly Color Accent = Color.FromArgb(76, 141, 255);
    public static readonly Color Green = Color.FromArgb(74, 222, 128);
    public static readonly Color Amber = Color.FromArgb(255, 181, 71);
    public static readonly Color Red = Color.FromArgb(255, 90, 95);

    public static Font Font(float size, FontStyle style = FontStyle.Regular) => new("Segoe UI", size, style);

    /// <summary>A dark title bar, to match (Windows 10 2004 and later).</summary>
    public static void DarkTitleBar(Form window)
    {
        var dark = 1;
        _ = DwmSetWindowAttribute(window.Handle, 20, ref dark, sizeof(int));
    }

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    /// <summary>A size for 100% display scaling, grown with Windows' scaling like the text.</summary>
    public static int Px(this Control control, int pixels) => control.LogicalToDeviceUnits(pixels);

    public static Padding Pad(this Control control, int all) => new(control.Px(all));

    public static Padding Pad(this Control control, int left, int top, int right, int bottom) =>
        new(control.Px(left), control.Px(top), control.Px(right), control.Px(bottom));

    /// <summary>The colour a control sits on: a card's fill, or the first parent that isn't see-through.</summary>
    public static Color Behind(Control control)
    {
        for (var parent = control.Parent; parent is not null; parent = parent.Parent)
        {
            if (parent is global::DeskPilot.Agent.Card)
            {
                return Card;
            }
            if (parent.BackColor.A == 255)
            {
                return parent.BackColor;
            }
        }
        return Background;
    }

    public static GraphicsPath Rounded(Rectangle box, int radius)
    {
        var path = new GraphicsPath();
        var d = radius * 2;
        path.AddArc(box.X, box.Y, d, d, 180, 90);
        path.AddArc(box.Right - d, box.Y, d, d, 270, 90);
        path.AddArc(box.Right - d, box.Bottom - d, d, d, 0, 90);
        path.AddArc(box.X, box.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}

/// <summary>A rounded card. Its colour is painted as the background, so see-through labels on it show it.</summary>
class Card : Panel
{
    public Card()
    {
        DoubleBuffered = true;
        // Paints all of it again when it changes size, or the old rounded edge stays behind.
        ResizeRedraw = true;
        Padding = this.Pad(16);
        BackColor = Theme.Background;
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        e.Graphics.Clear(Theme.Behind(this));
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = Theme.Rounded(new Rectangle(0, 0, Width - 1, Height - 1), this.Px(14));
        using var fill = new SolidBrush(Theme.Card);
        using var edge = new Pen(Theme.Border);
        e.Graphics.FillPath(fill, path);
        e.Graphics.DrawPath(edge, path);
    }
}

/// <summary>A rounded button like the phone app's: filled with the accent colour, or raised on the card.</summary>
sealed class PillButton : Button
{
    readonly bool primary;
    bool hovered;

    public PillButton(string text, bool primary = false, Color? textColour = null)
    {
        this.primary = primary;
        Text = text;
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Font = Theme.Font(10, FontStyle.Bold);
        ForeColor = textColour ?? (primary ? Color.White : Theme.Text);
        Height = this.Px(40);
        Fit();
        Cursor = Cursors.Hand;
        Margin = this.Pad(0, 0, 10, 10);
        MouseEnter += (_, _) => { hovered = true; Invalidate(); };
        MouseLeave += (_, _) => { hovered = false; Invalidate(); };
    }

    /// <summary>Makes the button as wide as its text.</summary>
    public void Fit() => Width = TextRenderer.MeasureText(Text, Font).Width + this.Px(40);

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Theme.Behind(this));
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var colour = primary ? Theme.Accent : Theme.Raised;
        if (hovered)
        {
            colour = ControlPaint.Light(colour, 0.15f);
        }
        if (!Enabled)
        {
            colour = Theme.Border;
        }
        using var path = Theme.Rounded(new Rectangle(0, 0, Width - 1, Height - 1), Height / 2 - 1);
        using var fill = new SolidBrush(colour);
        e.Graphics.FillPath(fill, path);
        TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, Enabled ? ForeColor : Theme.Muted,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
}

/// <summary>One status card: a title, a coloured dot and a short text, which wraps onto a second line.</summary>
sealed class StatusCard : Card
{
    readonly Label title;
    readonly Label value;
    Color dot = Theme.Muted;

    public StatusCard(string name)
    {
        Padding = this.Pad(16, 12, 16, 8);
        Height = this.Px(96);
        Dock = DockStyle.Fill;
        value = new Label
        {
            Dock = DockStyle.Fill,
            ForeColor = Theme.Text,
            BackColor = Color.Transparent,
            Font = Theme.Font(11, FontStyle.Bold),
            Padding = this.Pad(0, 4, 0, 0),
            AutoEllipsis = true,
        };
        title = new Label
        {
            Text = name.ToUpperInvariant(),
            AutoSize = true,
            Dock = DockStyle.Top,
            ForeColor = Theme.Muted,
            BackColor = Color.Transparent,
            Font = Theme.Font(8.5f, FontStyle.Bold),
            Padding = this.Pad(16, 0, 0, 0),
        };
        Controls.Add(value);
        Controls.Add(title);
    }

    public void Show(string text, Color colour)
    {
        value.Text = text;
        dot = colour;
        Invalidate();
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        base.OnPaintBackground(e);
        var size = this.Px(9);
        using var brush = new SolidBrush(dot);
        e.Graphics.FillEllipse(brush, title.Left, title.Top + (title.Height - size) / 2, size, size);
    }
}
#endif
