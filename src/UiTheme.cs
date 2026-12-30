using System.Drawing.Drawing2D;

namespace Synbai.Office;

internal static class UiTheme
{
    public static readonly Color Canvas = Color.FromArgb(245, 247, 250);
    public static readonly Color Surface = Color.White;
    public static readonly Color Sidebar = Color.FromArgb(250, 251, 253);
    public static readonly Color Border = Color.FromArgb(220, 225, 233);
    public static readonly Color Text = Color.FromArgb(32, 41, 54);
    public static readonly Color Muted = Color.FromArgb(103, 114, 130);
    public static readonly Color Accent = Color.FromArgb(30, 126, 103);
    public static readonly Color AccentHover = Color.FromArgb(24, 105, 86);
    public static readonly Color AccentLight = Color.FromArgb(231, 244, 239);
    public static readonly Color Secondary = Color.FromArgb(241, 244, 248);
    public static readonly Color SecondaryHover = Color.FromArgb(231, 235, 241);

    public static RoundedButton Button(string text, ButtonKind kind = ButtonKind.Secondary) => new(text, kind);
}

internal enum ButtonKind { Primary, Secondary, Sidebar, Link }

internal sealed class RoundedButton : Button
{
    private readonly ButtonKind _kind;
    private bool _hovered;

    public RoundedButton(string text, ButtonKind kind)
    {
        Text = text;
        _kind = kind;
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        FlatAppearance.MouseDownBackColor = UiTheme.AccentHover;
        UseVisualStyleBackColor = false;
        Font = new Font("Segoe UI", 9.5F, FontStyle.Regular);
        Padding = new Padding(12, 8, 12, 8);
        Margin = new Padding(4, 3, 4, 3);
        MinimumSize = new Size(0, kind == ButtonKind.Sidebar ? 38 : 40);
        TextAlign = kind == ButtonKind.Sidebar ? ContentAlignment.MiddleLeft : ContentAlignment.MiddleCenter;
        Cursor = Cursors.Hand;
        SetColors();
        MouseEnter += (_, _) => { _hovered = true; SetColors(); Invalidate(); };
        MouseLeave += (_, _) => { _hovered = false; SetColors(); Invalidate(); };
        Resize += (_, _) => UpdateRegion();
    }

    private void SetColors()
    {
        (BackColor, ForeColor) = _kind switch
        {
            ButtonKind.Primary => (_hovered ? UiTheme.AccentHover : UiTheme.Accent, Color.White),
            ButtonKind.Sidebar => (_hovered ? UiTheme.SecondaryHover : UiTheme.Sidebar, UiTheme.Text),
            ButtonKind.Link => (_hovered ? UiTheme.AccentLight : UiTheme.Surface, UiTheme.Accent),
            _ => (_hovered ? UiTheme.SecondaryHover : UiTheme.Secondary, UiTheme.Text),
        };
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
        using var path = RoundedRect(rect, 9);
        using var fill = new SolidBrush(BackColor);
        e.Graphics.FillPath(fill, path);
        if (_kind is ButtonKind.Secondary or ButtonKind.Link)
        {
            using var pen = new Pen(_kind == ButtonKind.Link ? UiTheme.Border : UiTheme.Border);
            e.Graphics.DrawPath(pen, path);
        }

        var textRect = Rectangle.Inflate(rect, -Padding.Left, -Padding.Top);
        var alignment = TextAlign switch
        {
            ContentAlignment.MiddleLeft or ContentAlignment.TopLeft or ContentAlignment.BottomLeft => TextFormatFlags.Left,
            ContentAlignment.MiddleRight or ContentAlignment.TopRight or ContentAlignment.BottomRight => TextFormatFlags.Right,
            _ => TextFormatFlags.HorizontalCenter,
        };
        TextRenderer.DrawText(e.Graphics, Text, Font, textRect, ForeColor,
            alignment | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

        if (Focused && ShowFocusCues)
        {
            var focusRect = Rectangle.Inflate(rect, -4, -4);
            ControlPaint.DrawFocusRectangle(e.Graphics, focusRect, ForeColor, BackColor);
        }
    }

    private void UpdateRegion()
    {
        if (Width <= 0 || Height <= 0) return;
        using var path = RoundedRect(new Rectangle(0, 0, Width, Height), 9);
        Region = new Region(path);
    }

    internal static GraphicsPath RoundedRect(Rectangle bounds, int radius)
    {
        int d = Math.Max(2, radius * 2);
        var path = new GraphicsPath();
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}

internal sealed class CardPanel : Panel
{
    public CardPanel()
    {
        BackColor = UiTheme.Surface;
        Padding = new Padding(18);
        Margin = new Padding(0, 0, 0, 14);
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.Clear(Parent?.BackColor ?? UiTheme.Canvas);
        var rect = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
        using var path = RoundedButton.RoundedRect(rect, 12);
        using var fill = new SolidBrush(UiTheme.Surface);
        using var pen = new Pen(UiTheme.Border);
        e.Graphics.FillPath(fill, path);
        e.Graphics.DrawPath(pen, path);
    }
}
