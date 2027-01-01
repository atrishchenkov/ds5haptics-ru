using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

internal sealed class ChoiceItem
{
    public readonly string Value;
    public readonly string Label;
    public ChoiceItem(string value, string label) { Value = value; Label = label; }
    public override string ToString() { return Label; }
}

internal sealed class ModernCard : Panel
{
    public Color FillColor = Color.FromArgb(26, 34, 52);
    public Color BorderColor = Color.FromArgb(40, 52, 78);
    public int Radius = 10;

    public ModernCard()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        using (var path = RoundPath(rect, Radius))
        using (var br = new SolidBrush(Enabled ? FillColor : Color.FromArgb(20, 26, 40)))
        using (var pen = new Pen(Enabled ? BorderColor : Color.FromArgb(30, 38, 56), 1))
        {
            e.Graphics.FillPath(br, path);
            e.Graphics.DrawPath(pen, path);
        }
    }

    public static GraphicsPath RoundPath(Rectangle r, int rad)
    {
        int d = Math.Max(2, rad * 2);
        var gp = new GraphicsPath();
        gp.AddArc(r.X, r.Y, d, d, 180, 90);
        gp.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        gp.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        gp.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        gp.CloseFigure();
        return gp;
    }
}

internal sealed class ToggleSwitch : Control
{
    bool isChecked;
    public event EventHandler CheckedChanged;

    public bool Checked
    {
        get { return isChecked; }
        set
        {
            if (isChecked == value) return;
            isChecked = value;
            Invalidate();
            if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty);
        }
    }

    public ToggleSwitch()
    {
        DoubleBuffered = true;
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
    }

    protected override void OnClick(EventArgs e)
    {
        if (!Enabled) return;
        Checked = !Checked;
        base.OnClick(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        int availW = Math.Max(24, Width - 6);
        int availH = Math.Max(14, Height - 6);
        int h = Math.Min(availH, Math.Max(14, (int)Math.Round(availW * 0.56)));
        int w = Math.Min(availW, (int)Math.Round(h * 1.85));
        int tx = (Width - w) / 2;
        int ty = (Height - h) / 2;
        var track = new Rectangle(tx, ty, w, h);
        Color onCol = Enabled ? Color.FromArgb(79, 124, 255) : Color.FromArgb(55, 76, 130);
        Color offCol = Enabled ? Color.FromArgb(56, 70, 98) : Color.FromArgb(36, 44, 62);
        using (var gp = ModernCard.RoundPath(track, h / 2))
        using (var br = new SolidBrush(isChecked ? onCol : offCol))
        {
            e.Graphics.FillPath(br, gp);
        }
        int pad = Math.Max(3, h / 7);
        int knob = h - pad * 2;
        int kx = isChecked ? (track.Right - pad - knob) : (track.Left + pad);
        using (var kbr = new SolidBrush(Enabled ? Color.White : Color.FromArgb(150, 160, 178)))
        {
            e.Graphics.FillEllipse(kbr, kx, track.Top + pad, knob, knob);
        }
    }
}

internal sealed class BatteryBar : Control
{
    public int Percent = -1;
    public bool Charging;

    public BatteryBar()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var bg = new Rectangle(0, 0, Width - 1, Height - 1);
        using (var gp = ModernCard.RoundPath(bg, Height / 2))
        using (var br = new SolidBrush(Color.FromArgb(34, 44, 68)))
            e.Graphics.FillPath(br, gp);

        if (Percent >= 0)
        {
            Color col = Percent <= 20 ? Color.FromArgb(239, 68, 68)
                      : Percent <= 50 ? Color.FromArgb(245, 158, 11)
                      : Color.FromArgb(34, 197, 94);
            int fw = Math.Max(Height, (int)Math.Round((Width - 1) * Math.Max(0, Math.Min(100, Percent)) / 100.0));
            var fg = new Rectangle(0, 0, Math.Min(Width - 1, fw), Height - 1);
            using (var gp = ModernCard.RoundPath(fg, Height / 2))
            using (var br = new SolidBrush(col))
                e.Graphics.FillPath(br, gp);
        }
    }
}
