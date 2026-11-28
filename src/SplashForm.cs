using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace InkLayer
{
    internal sealed class SplashForm : Form
    {
        private readonly LayeredSurface surface = new LayeredSurface();
        private readonly Timer lifeTimer;
        private readonly string message;
        private readonly int durationMs;

        public SplashForm() : this("已启动", 1200) { }

        public SplashForm(string text, int showMs)
        {
            message = text;
            durationMs = showMs;

            int w;
            int h;
            using (Font probeFont = PickFont(42f))
            using (Bitmap probe = new Bitmap(1, 1))
            using (Graphics pg = Graphics.FromImage(probe))
            {
                pg.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                SizeF textSize = pg.MeasureString(message, probeFont, PointF.Empty, StringFormat.GenericTypographic);
                float dpi = pg.DpiX > 0 ? pg.DpiX : 96f;
                int pad = (int)Math.Round(dpi / 2.54f);   // ~1 cm breathing room

                w = (int)Math.Ceiling(textSize.Width) + pad * 2;
                h = (int)Math.Ceiling(w / 1.618f);       // golden ratio stays
                int minHeight = (int)Math.Ceiling(textSize.Height) + pad * 2;
                if (h < minHeight) h = minHeight;
                if (w < (int)Math.Ceiling(h * 1.618f)) w = (int)Math.Ceiling(h * 1.618f);
            }

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            Size = new Size(w, h);
            Rectangle area = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(area.Left + (area.Width - w) / 2, area.Top + (area.Height - h) / 2);

            using (Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                    g.Clear(Color.Transparent);

                    Rectangle card = new Rectangle(0, 0, w - 1, h - 1);
                    int radius = Math.Max(14, Math.Min(26, h / 7));
                    using (GraphicsPath path = RoundRect(card, radius))
                    using (SolidBrush bg = new SolidBrush(Color.FromArgb(255, 255, 255, 255)))
                    using (Pen border = new Pen(Color.FromArgb(255, 225, 225, 225), 1f))
                    {
                        g.FillPath(bg, path);
                        g.DrawPath(border, path);
                    }

                    using (Font font = PickFont(42f))
                    using (SolidBrush ink = new SolidBrush(Color.FromArgb(255, 28, 28, 28)))
                    using (StringFormat sf = new StringFormat())
                    {
                        sf.Alignment = StringAlignment.Center;
                        sf.LineAlignment = StringAlignment.Center;
                        g.DrawString(message, font, ink, new RectangleF(0, 0, w, h), sf);
                    }
                }
                surface.EnsureSize(w, h);
                surface.CopyFrom(bmp);
            }

            lifeTimer = new Timer();
            lifeTimer.Interval = durationMs;
            lifeTimer.Tick += delegate { lifeTimer.Stop(); Close(); };
        }

        private static Font PickFont(float size)
        {
            string[] candidates = new string[]
            {
                "Microsoft YaHei UI Light", "Microsoft YaHei Light", "Microsoft YaHei UI", "Microsoft YaHei", "SimSun"
            };
            foreach (string name in candidates)
            {
                try
                {
                    Font f = new Font(name, size, FontStyle.Regular, GraphicsUnit.Point);
                    if (f.Name.IndexOf("YaHei", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        f.Name.IndexOf("SimSun", StringComparison.OrdinalIgnoreCase) >= 0)
                        return f;
                    f.Dispose();
                }
                catch { }
            }
            return new Font(FontFamily.GenericSansSerif, size, FontStyle.Regular, GraphicsUnit.Point);
        }

        private static GraphicsPath RoundRect(Rectangle r, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int d = radius * 2;
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE |
                              Native.WS_EX_TOPMOST | Native.WS_EX_TRANSPARENT;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            surface.Present(Handle, Left, Top);
            Native.SetWindowPos(Handle, new IntPtr(-1), Left, Top, Width, Height, 0x0001 | 0x0002 | 0x0010);
            Log.Write("splash shown: " + message + " size=" + Width + "x" + Height + " for " + durationMs + "ms");
            lifeTimer.Start();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            Log.Write("splash closed");
            base.OnFormClosed(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                lifeTimer.Dispose();
                surface.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}

