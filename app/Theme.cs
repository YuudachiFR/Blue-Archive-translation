using System.Drawing.Drawing2D;

namespace BATraduction;

public static class Theme
{
    public static readonly Color Background = Color.FromArgb(22, 24, 29);
    public static readonly Color Card = Color.FromArgb(32, 35, 43);
    public static readonly Color Border = Color.FromArgb(46, 50, 60);
    public static readonly Color Text = Color.FromArgb(232, 234, 240);
    public static readonly Color TextMuted = Color.FromArgb(154, 163, 178);
    public static readonly Color Accent = Color.FromArgb(45, 156, 255);
    public static readonly Color Success = Color.FromArgb(61, 220, 151);
    public static readonly Color Warning = Color.FromArgb(255, 181, 71);
    public static readonly Color Error = Color.FromArgb(255, 92, 108);
    public static readonly Color ButtonBackground = Color.FromArgb(48, 52, 63);

    public static readonly Font Title = new("Segoe UI Semibold", 18f);
    public static readonly Font Subtitle = new("Segoe UI", 9.5f);
    public static readonly Font CardTitle = new("Segoe UI Semibold", 11f);
    public static readonly Font Normal = new("Segoe UI", 9.5f);
    public static readonly Font Bold = new("Segoe UI Semibold", 9.5f);
    public static readonly Font Large = new("Segoe UI Semibold", 16f);

    public static Button Button(string text, bool primary = false)
    {
        var b = new Button
        {
            Text = text,
            AutoSize = true,
            FlatStyle = FlatStyle.Flat,
            BackColor = primary ? Accent : ButtonBackground,
            ForeColor = Color.White,
            Font = Bold,
            Cursor = Cursors.Hand,
            Padding = new Padding(10, 4, 10, 4),
            Margin = new Padding(0, 0, 8, 0),
            UseVisualStyleBackColor = false,
        };
        b.FlatAppearance.BorderSize = 0;
        b.FlatAppearance.MouseOverBackColor = ControlPaint.Light(b.BackColor, 0.15f);
        b.FlatAppearance.MouseDownBackColor = ControlPaint.Dark(b.BackColor, 0.05f);
        b.EnabledChanged += (_, _) => b.ForeColor = b.Enabled ? Color.White : TextMuted;
        return b;
    }

    public static Label Label(string text = "", Font font = null, Color? color = null) => new()
    {
        Text = text,
        AutoSize = true,
        Font = font ?? Normal,
        ForeColor = color ?? Text,
        BackColor = Color.Transparent,
    };

    public static GraphicsPath Rounded(Rectangle r, int radius)
    {
        var p = new GraphicsPath();
        int d = radius * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}

public class CardPanel : Panel
{
    public CardPanel()
    {
        DoubleBuffered = true;
        BackColor = Theme.Background;
        Padding = new Padding(16, 14, 16, 14);
        Margin = new Padding(0, 0, 0, 12);
        ResizeRedraw = true;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = Theme.Rounded(r, 10);
        using var fill = new SolidBrush(Theme.Card);
        using var border = new Pen(Theme.Border);
        e.Graphics.FillPath(fill, path);
        e.Graphics.DrawPath(border, path);
    }
}

public class Dot : Control
{
    Color _color = Theme.TextMuted;
    public Color Color { get => _color; set { _color = value; Invalidate(); } }

    public Dot()
    {
        SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
        BackColor = Color.Transparent;
        Size = new Size(12, 12);
        Margin = new Padding(0, 6, 6, 0);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var b = new SolidBrush(_color);
        e.Graphics.FillEllipse(b, 1, 1, Width - 3, Height - 3);
    }
}

public class Bar : Control
{
    float _value;
    public float Value { get => _value; set { _value = Math.Clamp(value, 0, 1); Invalidate(); } }
    public Color FillColor { get; set; } = Theme.Accent;

    public Bar()
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
        BackColor = Theme.Card;
        Height = 10;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.Clear(BackColor);
        var track = new Rectangle(0, 0, Width - 1, Height - 1);
        using (var p = Theme.Rounded(track, Height / 2 - 1))
        using (var b = new SolidBrush(Theme.Border))
            e.Graphics.FillPath(b, p);
        int width = (int)((Width - 1) * _value);
        if (width < Height) return;
        using (var p = Theme.Rounded(new Rectangle(0, 0, width, Height - 1), Height / 2 - 1))
        using (var b = new SolidBrush(_value > 0.9f ? Theme.Error : _value > 0.75f ? Theme.Warning : FillColor))
            e.Graphics.FillPath(b, p);
    }
}

public class Chart : Control
{
    readonly Queue<float> _values = new();
    const int Points = 60;

    public Chart()
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Card;
        Height = 70;
    }

    public void Add(float percent)
    {
        _values.Enqueue(Math.Clamp(percent, 0, 100));
        while (_values.Count > Points) _values.Dequeue();
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(BackColor);
        using (var grid = new Pen(Theme.Border) { DashStyle = DashStyle.Dot })
            for (int i = 1; i < 4; i++)
                g.DrawLine(grid, 0, Height * i / 4f, Width, Height * i / 4f);
        if (_values.Count < 2) return;
        var v = _values.ToArray();
        float step = (Width - 1f) / (Points - 1);
        float x0 = Width - 1 - step * (v.Length - 1);
        var pts = v.Select((val, i) => new PointF(x0 + i * step, Height - 2 - (Height - 4) * val / 100f)).ToArray();
        using (var area = new GraphicsPath())
        {
            area.AddLines(pts);
            area.AddLine(pts[^1], new PointF(pts[^1].X, Height));
            area.AddLine(new PointF(pts[^1].X, Height), new PointF(pts[0].X, Height));
            area.CloseFigure();
            using var fill = new LinearGradientBrush(new Rectangle(0, 0, Width, Height),
                Color.FromArgb(110, Theme.Accent), Color.FromArgb(10, Theme.Accent), LinearGradientMode.Vertical);
            g.FillPath(fill, area);
        }
        using var line = new Pen(Theme.Accent, 2f);
        g.DrawLines(line, pts);
    }
}
