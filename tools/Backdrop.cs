using System; using System.Drawing; using System.Drawing.Drawing2D; using System.Runtime.InteropServices; using System.Windows.Forms;
public class Backdrop : Form {   // a drawn sunset sea behind the demo pictures; it never becomes the active window
  int full, top; public Backdrop(Rectangle r, int screen) { full = screen; top = r.Y; FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual; ShowInTaskbar = false; Bounds = r; DoubleBuffered = true; }
  protected override bool ShowWithoutActivation { get { return true; } }
  protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ExStyle |= 0x8000000 | 0x80 | 8; return c; } }
  protected override void OnPaint(PaintEventArgs e) { var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TranslateTransform(0, -top);
    using (var b = new LinearGradientBrush(new Rectangle(0, -1, 10, full + 2), Color.FromArgb(58, 24, 84), Color.FromArgb(255, 170, 110), 90f)) g.FillRectangle(b, 0, 0, Width, full);
    using (var s = new SolidBrush(Color.FromArgb(255, 226, 160))) g.FillEllipse(s, Width * 0.62f, 170, 190, 190);
    Color[] c = { Color.FromArgb(168, 60, 96), Color.FromArgb(96, 34, 92), Color.FromArgb(44, 18, 66) };
    for (int i = 0; i < 6; i++) { float y = i < 3 ? 300 + i * 70 : full - 150 + (i - 3) * 45; var p = new GraphicsPath(); p.StartFigure(); var l = new PointF[Width / 8 + 2]; for (int x = 0; x < l.Length; x++) l[x] = new PointF(x * 8, y + 24 * (float)Math.Sin(x * 8 / 150.0 + i * 1.9)); p.AddLines(l); p.AddLine(Width, full, 0, full); using (var s = new SolidBrush(c[i % 3])) g.FillPath(s, p); } }
}
