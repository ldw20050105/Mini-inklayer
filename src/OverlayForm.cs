using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace InkLayer
{
    internal sealed class OverlayForm : Form
    {
        private const int HoldToggleMs = 700;

        private static readonly int[] PenSteps = new int[] { 1, 2, 3, 5, 7, 9, 12 };

        private static readonly Color[] Palette = new Color[]
        {
            Color.Black, Color.White, Color.FromArgb(230, 30, 30), Color.FromArgb(255, 140, 0),
            Color.FromArgb(250, 210, 0), Color.FromArgb(30, 170, 70), Color.FromArgb(30, 110, 230),
            Color.FromArgb(150, 60, 200)
        };

        // cached GDI objects: created once, never per frame
        private readonly SolidBrush bgDraw = new SolidBrush(Color.FromArgb(1, 0, 0, 0));
        private readonly SolidBrush bgClear = new SolidBrush(Color.FromArgb(0, 0, 0, 0));
        private readonly SolidBrush badgeBrush = new SolidBrush(Color.FromArgb(225, 22, 150, 70));
        private readonly Pen badgeBorder = new Pen(Color.FromArgb(235, 255, 255, 255), 2f);
        private readonly SolidBrush dotRingBrush = new SolidBrush(Color.FromArgb(235, 255, 255, 255));
        private readonly SolidBrush whiteBrush = new SolidBrush(Color.FromArgb(255, 255, 255, 255));
        private readonly Font badgeFont = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Pen chevronPen = new Pen(Color.FromArgb(255, 255, 255, 255), 2.2f);
        private readonly Pen eraserOuter = new Pen(Color.FromArgb(220, 0, 0, 0), 3f);
        private readonly Pen eraserDash = CreateDashPen();
        private readonly Pen previewShadow = new Pen(Color.FromArgb(70, 0, 0, 0), 3f);
        private readonly Pen previewWhite = new Pen(Color.FromArgb(255, 255, 255, 255), 1f);
        private readonly SolidBrush paletteBg = new SolidBrush(Color.FromArgb(235, 20, 20, 20));
        private readonly Pen paletteBorder = new Pen(Color.FromArgb(200, 255, 255, 255), 1.4f);
        private readonly Pen paletteSel = new Pen(Color.FromArgb(255, 255, 210, 60), 2.4f);
        private readonly SolidBrush[] paletteBrushes;

        private static Pen CreateDashPen()
        {
            Pen p = new Pen(Color.FromArgb(235, 255, 255, 255), 1.6f);
            p.DashStyle = DashStyle.Dash;
            return p;
        }

        private readonly Config config;
        private readonly LayeredSurface surface = new LayeredSurface();
        private readonly Rectangle bounds;

        private Bitmap canvas;
        private List<Element> elements = new List<Element>();
        private List<Stroke> strokes = new List<Stroke>();

        private bool drawMode;
        private bool erasing;
        private bool rightDown;
        private bool rightHoldFired;
        private DateTime rightDownAt;
        private Point rightDownPoint;
        private bool rightMoved;
        private bool rightWheelUsed;
        private bool rightToggleFired;

        // pass-through right button is taken over on press, so the system never
        // sees a press whose release we would have to swallow (that leaves the
        // right button stuck down and corrupts all later input)
        private bool hookSuppress;
        private bool hookDragging;
        private bool hookToggled;
        private IntPtr hookTarget;
        private DateTime hookDownAt;
        private Point hookDownPoint;
        private Timer holdToggleTimer;
        private Timer rightTimer;
        private Stroke activeStroke;
        private EraseOp activeErase;
        private Point lastPoint;
        private bool hasLastPoint;

        private int colorIndex;
        private int penWidth;
        private int penStepIndex;
        private int eraserSize;

        private Rectangle lastUiRect = Rectangle.Empty;
        private IntPtr mouseHook = IntPtr.Zero;
        private Native.LowLevelMouseProc hookProc;
        private Timer previewTimer;
        private bool showPreview;
        private bool paletteOpen;
        private bool draggingBadge;
        private Point badgeGrab;
        private Point previewAt;
        private Cursor crossCursor;
        private int crossCursorSize = -1;

        public event EventHandler HotkeyToggle;
        public event EventHandler HotkeyClear;
        public event EventHandler HotkeyShot;
        public event EventHandler HotkeySettings;

        public bool DrawMode { get { return drawMode; } }
        public int PenWidth { get { return penWidth; } }
        public Color CurrentColor { get { return Palette[colorIndex]; } }

        public OverlayForm(Config cfg)
        {
            config = cfg;
            penWidth = Math.Max(1, Math.Min(12, cfg.PenWidth));
            penStepIndex = IndexOfStep(penWidth);
            eraserSize = cfg.EraserSize;
            colorIndex = Math.Max(0, Math.Min(Palette.Length - 1, cfg.ColorIndex));
            paletteBrushes = new SolidBrush[Palette.Length];
            for (int i = 0; i < Palette.Length; i++) paletteBrushes[i] = new SolidBrush(Palette[i]);

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            Bounds = SystemInformation.VirtualScreen;
            bounds = SystemInformation.VirtualScreen;
            DoubleBuffered = false;

            int w = Math.Max(1, bounds.Width);
            int h = Math.Max(1, bounds.Height);
            canvas = new Bitmap(w, h, PixelFormat.Format32bppPArgb);

            rightTimer = new Timer();
            rightTimer.Interval = 40;
            rightTimer.Tick += RightTimerTick;

            holdToggleTimer = new Timer();
            holdToggleTimer.Interval = HoldToggleMs;
            holdToggleTimer.Tick += HoldToggleTick;

            previewTimer = new Timer();
            previewTimer.Interval = 1200;
            previewTimer.Tick += PreviewTimerTick;

            int ex = Native.GetWindowLong(Handle, Native.GWL_EXSTYLE);
            Native.SetWindowLong(Handle, Native.GWL_EXSTYLE,
                ex | Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOPMOST;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        // ---------------------------------------------------------------- mode
        private int cursorDpi = -1;

        private float CurrentDpi()
        {
            try { return DeviceDpi; }
            catch { return 96f; }
        }

        private Cursor GetCrossCursor()
        {
            int idx = Math.Max(0, Math.Min(2, config.CursorSize));
            int dpi = (int)Math.Round(CurrentDpi());

            if (crossCursor != null && crossCursorSize == idx && cursorDpi == dpi)
                return crossCursor;

            if (crossCursor != null) { crossCursor.Dispose(); crossCursor = null; }
            crossCursor = BuildCrossCursor(idx, dpi);
            crossCursorSize = idx;
            cursorDpi = dpi;
            return crossCursor;
        }

        private static Cursor BuildCrossCursor(int idx, int dpi)
        {
            using (Bitmap bmp = BuildCrossBitmap(idx, dpi))
                return new Cursor(bmp.GetHicon());
        }

        internal static Bitmap BuildCrossBitmap(int idx, int dpi)
        {
            float scale = dpi / 96f;
            int armWanted;
            float penW;
            if (idx == 2)      { armWanted = (int)Math.Round(15 * 1.2f * scale); penW = Math.Max(1f, (float)Math.Round(3f * scale)); }
            else if (idx == 1) { armWanted = (int)Math.Round(15 * scale);         penW = Math.Max(1f, (float)Math.Round(2f * scale)); }
            else                { armWanted = (int)Math.Round(12 * scale);        penW = Math.Max(1f, (float)Math.Round(1f * scale)); }

            int dim = armWanted * 2 + 2;
            if (dim > 256) dim = 256;
            if (dim < 9) dim = 9;
            int arm = Math.Max(2, (dim - 2) / 2);
            int c = dim / 2;
            Log.Write("cursor build idx=" + idx + " dpi=" + dpi + " dim=" + dim + " arm=" + arm +
                      " pen=" + penW.ToString("0.0"));

            Bitmap bmp = new Bitmap(dim, dim, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.None;

                using (Pen halo = new Pen(Color.FromArgb(210, 255, 255, 255), penW + 2f))
                {
                    g.DrawLine(halo, c - arm, c, c + arm, c);
                    g.DrawLine(halo, c, c - arm, c, c + arm);
                }
                using (Pen ink = new Pen(Color.FromArgb(255, 0, 0, 0), penW))
                {
                    g.DrawLine(ink, c - arm, c, c + arm, c);
                    g.DrawLine(ink, c, c - arm, c, c + arm);
                }
            }
            return bmp;
        }

        public static void SaveCursorPreviews(string folder)
        {
            for (int i = 0; i < 3; i++)
            {
                using (Bitmap b = BuildCrossBitmap(i, 96))
                using (Bitmap big = new Bitmap(b.Width * 6, b.Height * 6))
                {
                    using (Graphics g = Graphics.FromImage(big))
                    {
                        g.Clear(Color.FromArgb(255, 40, 40, 40));
                        g.InterpolationMode = InterpolationMode.NearestNeighbor;
                        g.PixelOffsetMode = PixelOffsetMode.Half;
                        g.DrawImage(b, 0, 0, big.Width, big.Height);
                    }
                    big.Save(Path.Combine(folder, "cursor-" + i + ".png"), ImageFormat.Png);
                }
            }
        }

        public event EventHandler ModeChanged;

        public void SetDrawMode(bool on)
        {
            Log.Write("SetDrawMode " + on + " (was " + drawMode + ")");
            if (drawMode == on) return;
            drawMode = on;
            CancelInteraction();
            ApplyClickThrough(!on);
            Cursor = on ? GetCrossCursor() : Cursors.Default;
            Redraw();
            Present();
            if (ModeChanged != null) ModeChanged(this, EventArgs.Empty);
        }

        public void ToggleDrawMode()
        {
            SetDrawMode(!drawMode);
        }

        /// <summary>Startup state: transparent window that never blocks the desktop.</summary>
        public void InitializePassive()
        {
            drawMode = false;
            ApplyClickThrough(true);
            Cursor = Cursors.Default;
            InstallMouseHook();
            Redraw();
            Present();
            Log.Write("passive initialized (click-through)");
        }

        private void ApplyClickThrough(bool through)
        {
            int ex = Native.GetWindowLong(Handle, Native.GWL_EXSTYLE);
            if (through) ex |= Native.WS_EX_TRANSPARENT;
            else ex &= ~Native.WS_EX_TRANSPARENT;
            Native.SetWindowLong(Handle, Native.GWL_EXSTYLE, ex);
        }

        private void CancelInteraction()
        {
            activeStroke = null;
            activeErase = null;
            erasing = false;
            rightDown = false;
            rightMoved = false;
            rightWheelUsed = false;
            rightToggleFired = false;
            rightTimer.Stop();
            holdToggleTimer.Stop();
            SetMouseCapture(false);
            hasLastPoint = false;
        }

        private void SetMouseCapture(bool capture)
        {
            // keep a single place that touches WinForms' capture, so the
            // transparent (pass-through) state never keeps the mouse
            try { Capture = capture; } catch { }
        }

        // ---------------------------------------------------------------- rendering
        private SolidBrush BackgroundBrush()
        {
            return drawMode ? bgDraw : bgClear;
        }

        private bool InkVisible()
        {
            return drawMode || !config.HideInPassThrough;
        }

        private void Redraw()
        {
            using (Graphics g = Graphics.FromImage(canvas))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.FillRectangle(BackgroundBrush(), 0, 0, canvas.Width, canvas.Height);
                if (InkVisible())
                {
                    g.CompositingMode = CompositingMode.SourceOver;
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    Renderer.DrawStrokes(g, strokes, new Rectangle(0, 0, canvas.Width, canvas.Height));
                }
            }
            lastUiRect = Rectangle.Empty;
        }

        private void Rebuild()
        {
            strokes.Clear();
            for (int i = 0; i < elements.Count; i++)
            {
                Stroke s = elements[i] as Stroke;
                if (s != null) { strokes.Add(s); continue; }
                EraseOp op = elements[i] as EraseOp;
                if (op != null) ApplyEraseOp(strokes, op);
            }
        }

        private static void ApplyEraseOp(List<Stroke> list, EraseOp op)
        {
            for (int k = 0; k < op.Points.Count; k++)
            {
                Rectangle r = new Rectangle(op.Points[k].X - op.Size / 2, op.Points[k].Y - op.Size / 2,
                    op.Size, op.Size);
                List<Stroke> next = new List<Stroke>(list.Count);
                for (int i = 0; i < list.Count; i++)
                    next.AddRange(Renderer.Subtract(list[i], r));
                list.Clear();
                list.AddRange(next);
            }
        }

        private void PresentRaw()
        {
            surface.EnsureSize(canvas.Width, canvas.Height);
            surface.CopyFrom(canvas);
            surface.Present(Handle, bounds.X, bounds.Y);
        }

        private void Present()
        {
            DrawUi();
            PresentRaw();
        }

        private void RestoreUiArea()
        {
            if (lastUiRect.IsEmpty) return;
            using (Graphics g = Graphics.FromImage(canvas))
            {
                g.SetClip(lastUiRect);
                g.CompositingMode = CompositingMode.SourceCopy;
                g.FillRectangle(BackgroundBrush(), lastUiRect);
                g.CompositingMode = CompositingMode.SourceOver;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                Renderer.DrawStrokes(g, strokes, lastUiRect);
            }
        }

        private void DrawUi()
        {
            RestoreUiArea();
            Rectangle union = Rectangle.Empty;

            if (drawMode)
            {
                Rectangle badge = BadgeRect();
                using (Graphics g = Graphics.FromImage(canvas))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (GraphicsPath path = RoundRect(badge, 12))
                    {
                        g.FillPath(badgeBrush, path);
                        g.DrawPath(badgeBorder, path);
                    }
                    g.FillEllipse(dotRingBrush, badge.X + 9, badge.Y + badge.Height / 2 - 9, 18, 18);
                    g.FillEllipse(paletteBrushes[colorIndex], badge.X + 11, badge.Y + badge.Height / 2 - 7, 14, 14);
                    g.DrawString("绘制中  " + penWidth + "px", badgeFont, whiteBrush, badge.X + 34, badge.Y + 8);

                    Rectangle exp = ExpandRect();
                    Point p1 = new Point(exp.X + 8, exp.Y + 14);
                    Point p2 = new Point(exp.X + 15, exp.Y + 22);
                    Point p3 = new Point(exp.X + 22, exp.Y + 14);
                    g.DrawLines(chevronPen, new Point[] { p1, p2, p3 });

                    if (paletteOpen) DrawPalette(g);
                }
                union = badge;
                if (paletteOpen) union = Rectangle.Union(union, PaletteRect());

                if (!erasing && showPreview)
                {
                    RectangleF preview = PenPreviewRect();
                    DrawPenPreview(preview);
                    Rectangle pr = Rectangle.Round(preview);
                    pr.Inflate(3, 3);
                    union = Rectangle.Union(union, pr);
                }
            }

            if (erasing)
            {
                int s = Math.Max(6, eraserSize);
                Rectangle er = new Rectangle(mousePos.X - s / 2, mousePos.Y - s / 2, s, s);
                using (Graphics g = Graphics.FromImage(canvas))
                {
                    g.DrawRectangle(eraserOuter, er);
                    g.DrawRectangle(eraserDash, er);
                }
                union = union.IsEmpty ? er : Rectangle.Union(union, er);
            }

            if (!union.IsEmpty) union.Inflate(12, 12);
            lastUiRect = union;
        }

        private static int IndexOfStep(int width)
        {
            for (int i = 0; i < PenSteps.Length; i++)
                if (PenSteps[i] == width) return i;
            return -1;
        }

        private RectangleF PenPreviewRect()
        {
            float d = penWidth - 1f;
            if (d < 0f) d = 0f;
            float cx = mousePos.X + 13f;
            float cy = mousePos.Y + 13f;
            return new RectangleF(cx - d / 2f, cy - d / 2f, d, d);
        }

        private void DrawPenPreview(RectangleF r)
        {
            using (Graphics g = Graphics.FromImage(canvas))
            {
                g.SmoothingMode = SmoothingMode.None;
                // faint shadow so even a 1 px ring stays visible on white backgrounds
                RectangleF sh = r;
                sh.Inflate(2.2f, 2.2f);
                g.DrawEllipse(previewShadow, sh);

                if (penWidth <= 1)
                {
                    g.FillRectangle(whiteBrush, r.X + r.Width / 2f, r.Y + r.Height / 2f, 1, 1);
                    return;
                }
                g.DrawEllipse(previewWhite, r);
            }
        }

        private Rectangle BadgeRect()
        {
            int w = 176, h = 36, m = 18;
            int x = config.BadgeX >= 0 ? config.BadgeX : canvas.Width - w - m;
            int y = config.BadgeY >= 0 ? config.BadgeY : m;
            x = Math.Max(0, Math.Min(Math.Max(0, canvas.Width - w), x));
            y = Math.Max(0, Math.Min(Math.Max(0, canvas.Height - h), y));
            return new Rectangle(x, y, w, h);
        }

        private Rectangle ExpandRect()
        {
            Rectangle b = BadgeRect();
            return new Rectangle(b.Right - 30, b.Y, 30, b.Height);
        }

        private Rectangle PaletteRect()
        {
            Rectangle b = BadgeRect();
            return new Rectangle(b.X, b.Bottom + 8, 176, 84);
        }

        private Rectangle PaletteCell(int index)
        {
            Rectangle p = PaletteRect();
            int col = index % 4;
            int row = index / 4;
            return new Rectangle(p.X + 8 + col * 40, p.Y + 8 + row * 36, 40, 36);
        }

        private int PaletteIndexAt(Point pt)
        {
            for (int i = 0; i < Palette.Length; i++)
                if (PaletteCell(i).Contains(pt)) return i;
            return -1;
        }

        private void DrawPalette(Graphics g)
        {
            Rectangle p = PaletteRect();
            using (GraphicsPath path = RoundRect(p, 10))
            {
                g.FillPath(paletteBg, path);
                g.DrawPath(paletteBorder, path);
            }
            for (int i = 0; i < Palette.Length; i++)
            {
                Rectangle cell = PaletteCell(i);
                int cx = cell.X + cell.Width / 2;
                int cy = cell.Y + cell.Height / 2;
                g.FillEllipse(paletteBrushes[i], cx - 11, cy - 11, 22, 22);
                if (i == colorIndex)
                    g.DrawEllipse(paletteSel, cx - 14, cy - 14, 28, 28);
            }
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

        // ---------------------------------------------------------------- input
        private Point mousePos;

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!drawMode) return;
            mousePos = e.Location;

            if (e.Button == MouseButtons.Left)
            {
                if (HandleUiClick(e.Location)) return;
                activeStroke = new Stroke(Palette[colorIndex], penWidth);
                activeStroke.Points.Add(e.Location);
                elements.Add(activeStroke);
                strokes.Add(activeStroke);
                lastPoint = e.Location;
                hasLastPoint = true;
                Capture = true;
                DrawDot(activeStroke, e.Location);
                Present();
            }
            else if (e.Button == MouseButtons.Right)
            {
                rightDown = true;
                rightHoldFired = false;
                rightMoved = false;
                rightWheelUsed = false;
                rightToggleFired = false;
                rightDownAt = DateTime.Now;
                rightDownPoint = e.Location;
                erasing = false;
                rightTimer.Start();
            }
            else if (e.Button == MouseButtons.Middle)
            {
                DoActionForGesture(1);
            }
            else if (e.Button == MouseButtons.XButton1)
            {
                DoActionForGesture(4);
            }
            else if (e.Button == MouseButtons.XButton2)
            {
                DoActionForGesture(5);
            }
        }

        private bool HandleUiClick(Point pt)
        {
            if (paletteOpen)
            {
                int idx = PaletteIndexAt(pt);
                if (idx >= 0) colorIndex = idx;
                paletteOpen = false;
                Present();
                return true;
            }
            if (ExpandRect().Contains(pt))
            {
                paletteOpen = true;
                Present();
                return true;
            }
            Rectangle badge = BadgeRect();
            if (badge.Contains(pt))
            {
                draggingBadge = true;
                badgeGrab = new Point(pt.X - badge.X, pt.Y - badge.Y);
                return true;
            }
            return false;
        }

        private int ActionForGesture(int gesture)
        {
            if (config.MouseEraser == gesture) return 5;
            if (config.MouseColor == gesture) return 1;
            if (config.MouseUndo == gesture) return 2;
            if (config.MouseClear == gesture) return 3;
            if (config.MouseShot == gesture) return 4;
            return 0;
        }

        private void DoActionForGesture(int gesture)
        {
            int action = ActionForGesture(gesture);
            if (action == 5) return;
            DoMouseAction(action);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            mousePos = e.Location;
            if (!drawMode) return;

            if (showPreview && (Math.Abs(e.X - previewAt.X) > 1 || Math.Abs(e.Y - previewAt.Y) > 1))
            {
                showPreview = false;
                previewTimer.Stop();
                Present();
            }

            if (draggingBadge)
            {
                Rectangle badge = BadgeRect();
                int nx = e.Location.X - badgeGrab.X;
                int ny = e.Location.Y - badgeGrab.Y;
                nx = Math.Max(0, Math.Min(Math.Max(0, canvas.Width - badge.Width), nx));
                ny = Math.Max(0, Math.Min(Math.Max(0, canvas.Height - badge.Height), ny));
                config.BadgeX = nx;
                config.BadgeY = ny;
                Present();
                return;
            }

            if (rightDown && !rightMoved)
            {
                if (Math.Abs(e.X - rightDownPoint.X) > 6 || Math.Abs(e.Y - rightDownPoint.Y) > 6)
                    rightMoved = true;
            }

            if (erasing)
            {
                if (activeErase != null) EraseAt(e.Location);
                Present();
                return;
            }

            if (activeStroke != null && hasLastPoint)
            {
                int dx = e.Location.X - lastPoint.X;
                int dy = e.Location.Y - lastPoint.Y;
                if (dx * dx + dy * dy < 4) return;
                activeStroke.Points.Add(e.Location);
                using (Graphics g = Graphics.FromImage(canvas))
                using (Pen pen = new Pen(activeStroke.Color, activeStroke.Width))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    pen.LineJoin = LineJoin.Round;
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.DrawLine(pen, lastPoint, e.Location);
                }
                lastPoint = e.Location;
                Present();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (!drawMode) return;

            if (e.Button == MouseButtons.Left)
            {
                if (draggingBadge)
                {
                    draggingBadge = false;
                    config.Save();
                    Present();
                    return;
                }
                activeStroke = null;
                hasLastPoint = false;
                Capture = false;
            }
            else if (e.Button == MouseButtons.Right && rightDown)
            {
                rightTimer.Stop();
                rightDown = false;
                if (rightToggleFired)
                {
                    rightToggleFired = false;
                    rightMoved = false;
                    rightHoldFired = false;
                    return;
                }
                if (erasing)
                {
                    erasing = false;
                    activeErase = null;
                    Cursor = GetCrossCursor();
                    Present();
                }
                else if (!rightHoldFired)
                {
                    DoActionForGesture(2);
                }
                rightHoldFired = false;
            }
        }

        private void RightTimerTick(object sender, EventArgs e)
        {
            if (!rightDown || rightToggleFired) { rightTimer.Stop(); return; }
            double elapsed = (DateTime.Now - rightDownAt).TotalMilliseconds;

            // stationary hold: leave draw mode (cancels a not-yet-used eraser).
            // any wheel use during this hold keeps the eraser alive instead.
            if (elapsed >= HoldToggleMs)
            {
                if (!rightMoved && !rightWheelUsed && IsStillAt(rightDownPoint, 6))
                {
                    rightTimer.Stop();
                    rightToggleFired = true;
                    CancelEraseState();
                    Cursor = Cursors.Default;
                    Log.Write("right hold -> pass-through");
                    SetDrawMode(false);
                    return;
                }
                if (rightWheelUsed) Log.Write("hold toggle skipped (wheel)");
                rightTimer.Stop();
                return;
            }

            if (elapsed < 300 || erasing) return;

            rightHoldFired = true;
            if (ActionForGesture(3) != 5) { rightTimer.Stop(); return; }

            erasing = true;
            Cursor = GetCrossCursor();
            activeErase = new EraseOp(eraserSize);
            activeErase.Points.Add(rightDownPoint);
            elements.Add(activeErase);
            Present();
        }

        private static bool IsStillAt(Point origin, int tolerance)
        {
            Native.POINT p;
            if (!Native.GetCursorPos(out p)) return true;
            return Math.Abs(p.x - origin.X) <= tolerance && Math.Abs(p.y - origin.Y) <= tolerance;
        }

        private void CancelEraseState()
        {
            if (activeErase != null && activeErase.Points.Count <= 1)
                elements.Remove(activeErase);
            activeErase = null;
            erasing = false;
        }

        /// <summary>Pass-through mode: 1 s stationary right hold enters draw mode.</summary>
        private void HoldToggleTick(object sender, EventArgs e)
        {
            holdToggleTimer.Stop();
            if (drawMode || !hookSuppress || hookDragging || hookToggled) return;
            if (!IsStillAt(hookDownPoint, 6)) return;
            hookToggled = true;
            Log.Write("right hold -> draw mode");
            SetDrawMode(true);
        }

        private void DrawDot(Stroke s, Point p)
        {
            using (Graphics g = Graphics.FromImage(canvas))
            using (SolidBrush b = new SolidBrush(s.Color))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float r = s.Width / 2f;
                g.FillEllipse(b, p.X - r, p.Y - r, s.Width, s.Width);
            }
        }

        private void EraseAt(Point p)
        {
            if (activeErase == null) return;
            activeErase.Points.Add(p);
            Rectangle r = new Rectangle(p.X - eraserSize / 2, p.Y - eraserSize / 2, eraserSize, eraserSize);
            List<Stroke> next = new List<Stroke>(strokes.Count);
            for (int i = 0; i < strokes.Count; i++)
                next.AddRange(Renderer.Subtract(strokes[i], r));
            strokes.Clear();
            strokes.AddRange(next);

            // repaint only the eraser footprint (plus the previous cursor overlay)
            Rectangle dirty = r;
            if (!lastUiRect.IsEmpty) dirty = Rectangle.Union(dirty, lastUiRect);
            dirty.Inflate(8, 8);
            RepaintArea(dirty);
        }

        /// <summary>Repaint a clipped region from the stroke list instead of the whole canvas.</summary>
        private void RepaintArea(Rectangle area)
        {
            Rectangle clip = Rectangle.Intersect(area, new Rectangle(0, 0, canvas.Width, canvas.Height));
            if (clip.Width <= 0 || clip.Height <= 0) return;
            using (Graphics g = Graphics.FromImage(canvas))
            {
                g.SetClip(clip);
                g.CompositingMode = CompositingMode.SourceCopy;
                g.FillRectangle(BackgroundBrush(), clip);
                g.CompositingMode = CompositingMode.SourceOver;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                Renderer.DrawStrokes(g, strokes, clip);
            }
            lastUiRect = Rectangle.Empty;
        }

        private void PreviewTimerTick(object sender, EventArgs e)
        {
            previewTimer.Stop();
            showPreview = false;
            Present();
        }

        private void DoMouseAction(int action)
        {
            switch (action)
            {
                case 1: CycleColor(); break;
                case 2: Undo(); break;
                case 3: ClearAll(); Log.Write("mouse: clear"); break;
                case 4: TakeScreenshot(); break;
                default: break;
            }
        }

        private void AdjustWheel(int delta)
        {
            // using the wheel during a right-hold means "I am resizing the eraser",
            // so this hold must never turn into a mode switch
            if (rightDown)
            {
                rightWheelUsed = true;
                holdToggleTimer.Stop();
            }

            if (erasing)
            {
                int old = eraserSize;
                eraserSize = Math.Max(10, Math.Min(300, eraserSize + (delta > 0 ? 4 : -4)));
                if (eraserSize != old && activeErase != null)
                {
                    // keep recording what was actually erased, but do not erase
                    // just because the size changed
                    activeErase = new EraseOp(eraserSize);
                    elements.Add(activeErase);
                    Present();
                }
            }
            else
            {
                if (penStepIndex < 0)
                {
                    if (delta > 0)
                    {
                        int i = 0;
                        while (i < PenSteps.Length && PenSteps[i] <= penWidth) i++;
                        penStepIndex = (i < PenSteps.Length) ? i : PenSteps.Length - 1;
                    }
                    else
                    {
                        int i = PenSteps.Length - 1;
                        while (i >= 0 && PenSteps[i] >= penWidth) i--;
                        penStepIndex = (i >= 0) ? i : 0;
                    }
                }
                else
                {
                    penStepIndex = Math.Max(0, Math.Min(PenSteps.Length - 1, penStepIndex + (delta > 0 ? 1 : -1)));
                }
                penWidth = PenSteps[penStepIndex];
                config.PenWidth = penWidth;
                previewAt = mousePos;
                showPreview = true;
                previewTimer.Stop();
                previewTimer.Start();
            }
            Present();
        }

        // ---------------------------------------------------------------- commands
        public void CycleColor()
        {
            colorIndex = (colorIndex + 1) % Palette.Length;
            Log.Write("color -> " + Palette[colorIndex].Name + " (#" + colorIndex + ")");
            Present();
        }

        public void Undo()
        {
            if (elements.Count == 0) return;
            elements.RemoveAt(elements.Count - 1);
            Rebuild();
            Redraw();
            Present();
        }

        public void ClearAll()
        {
            elements.Clear();
            strokes.Clear();
            Rebuild();
            Redraw();
            Present();
        }

        public void AddDemoStrokes()
        {
            Stroke s1 = new Stroke(Palette[2], 9f);
            for (int x = 80; x <= 560; x += 6)
                s1.Points.Add(new Point(x, 220 + (int)(70 * Math.Sin(x / 55.0))));
            elements.Add(s1);
            strokes.Add(s1);

            Stroke s2 = new Stroke(Palette[6], 6f);
            s2.Points.Add(new Point(80, 360));
            s2.Points.Add(new Point(600, 360));
            elements.Add(s2);
            strokes.Add(s2);

            Stroke s3 = new Stroke(Palette[4], 14f);
            s3.Points.Add(new Point(700, 200));
            s3.Points.Add(new Point(820, 420));
            s3.Points.Add(new Point(940, 200));
            elements.Add(s3);
            strokes.Add(s3);

            Redraw();
            mousePos = new Point(720, 300);
            Present();
            Log.Write("demo strokes added: " + strokes.Count);
        }

        public void SimulateWheel(int delta)
        {
            AdjustWheel(delta);
        }

        public void ShowBadgeAt(int x, int y)
        {
            config.BadgeX = x;
            config.BadgeY = y;
            Present();
        }

        public void ApplyConfig()
        {
            penWidth = Math.Max(1, Math.Min(12, config.PenWidth));
            penStepIndex = IndexOfStep(penWidth);
            eraserSize = Math.Max(10, Math.Min(300, config.EraserSize));
            colorIndex = Math.Max(0, Math.Min(Palette.Length - 1, config.ColorIndex));
            Log.Write("apply config pen=" + penWidth + " step=" + penStepIndex + " eraser=" + eraserSize +
                      " hideInPass=" + config.HideInPassThrough + " cursor=" + config.CursorSize);
            if (drawMode) Cursor = GetCrossCursor();
            Redraw();
            Present();
        }

        public void SetPenWidth(int width)
        {
            penWidth = Math.Max(1, Math.Min(12, width));
            penStepIndex = IndexOfStep(penWidth);
            Present();
        }

        public void BenchSetup(int count)
        {
            Random rnd = new Random(7);
            for (int i = 0; i < count; i++)
            {
                Stroke s = new Stroke(Palette[i % Palette.Length], 3f);
                int x = rnd.Next(0, Math.Max(1, canvas.Width - 120));
                int y = rnd.Next(0, Math.Max(1, canvas.Height - 60));
                for (int k = 0; k < 40; k++) s.Points.Add(new Point(x + k * 2, y + rnd.Next(0, 30)));
                elements.Add(s);
                strokes.Add(s);
            }
            Redraw();
            Present();
        }

        public long Bench(int iterations, int mode)
        {
            System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < iterations; i++)
            {
                if (mode == 0) Present();
                else if (mode == 1) Redraw();
                else
                {
                    activeErase = new EraseOp(eraserSize);
                    activeErase.Points.Add(new Point(200 + (i % 40), 200));
                    elements.Add(activeErase);
                    EraseAt(new Point(200 + (i % 40), 200));
                }
            }
            sw.Stop();
            return sw.ElapsedMilliseconds;
        }
        public void ShowPaletteDemo()
        {
            mousePos = new Point(640, 360);
            paletteOpen = true;
            Present();
            Log.Write("palette demo open");
        }

        public void ShowPreviewDemo(int width)
        {
            penWidth = Math.Max(1, Math.Min(40, width));
            mousePos = new Point(640, 360);
            showPreview = true;
            using (Graphics g = Graphics.FromImage(canvas))
            using (SolidBrush dark = new SolidBrush(Color.FromArgb(255, 25, 25, 25)))
            {
                g.FillRectangle(dark, 590, 320, 140, 110);
            }
            Present();
            Log.Write("preview demo width=" + penWidth);
        }

        public void DemoEraseSweep()
        {
            erasing = true;
            for (int i = 0; i < 14; i++)
            {
                mousePos = new Point(260 + i * 36, 240 + i * 18);
                activeErase = new EraseOp(eraserSize);
                elements.Add(activeErase);
                EraseAt(mousePos);
                Present();
                System.Threading.Thread.Sleep(90);
            }
            erasing = false;
            activeErase = null;
            Present();
            Log.Write("erase sweep done, strokes=" + strokes.Count);
        }

        public string TakeScreenshot()
        {
            Log.Write("TakeScreenshot begin");
            bool wasVisible = Visible;
            Cursor previous = Cursor;

            // hide the badge / eraser cursor before capturing
            RestoreUiArea();
            lastUiRect = Rectangle.Empty;
            PresentRaw();

            if (wasVisible) Hide();
            Cursor = Cursors.Default;
            Application.DoEvents();
            System.Threading.Thread.Sleep(80);

            string path = null;
            try
            {
                Rectangle vb = bounds;
                using (Bitmap shot = new Bitmap(vb.Width, vb.Height, PixelFormat.Format32bppArgb))
                {
                    // when the ink is hidden in pass-through it still belongs in
                    // the screenshot, so compose it into a throwaway layer
                    Bitmap layer = canvas;
                    Bitmap temp = null;
                    if (!InkVisible())
                    {
                        temp = new Bitmap(canvas.Width, canvas.Height, PixelFormat.Format32bppPArgb);
                        using (Graphics tg = Graphics.FromImage(temp))
                        {
                            tg.CompositingMode = CompositingMode.SourceCopy;
                            tg.FillRectangle(bgClear, 0, 0, temp.Width, temp.Height);
                            tg.CompositingMode = CompositingMode.SourceOver;
                            tg.SmoothingMode = SmoothingMode.AntiAlias;
                            Renderer.DrawStrokes(tg, strokes, new Rectangle(0, 0, temp.Width, temp.Height));
                        }
                        layer = temp;
                    }
                    using (Graphics g = Graphics.FromImage(shot))
                    {
                        g.CopyFromScreen(vb.Location, Point.Empty, vb.Size, CopyPixelOperation.SourceCopy);
                        g.CompositingMode = CompositingMode.SourceOver;
                        g.DrawImage(layer, 0, 0, layer.Width, layer.Height);
                    }
                    if (temp != null) temp.Dispose();
                    string dir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                    string name = "InkShot_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".png";
                    path = Path.Combine(dir, name);
                    try
                    {
                        shot.Save(path, ImageFormat.Png);
                    }
                    catch (Exception saveError)
                    {
                        Log.Write("desktop save failed: " + saveError.Message + " -> fallback to app dir");
                        dir = AppDomain.CurrentDomain.BaseDirectory;
                        path = Path.Combine(dir, name);
                        shot.Save(path, ImageFormat.Png);
                    }
                    Log.Write("saved " + path);
                    try { Clipboard.SetImage(shot); } catch { }
                }
            }
            finally
            {
                if (wasVisible) Show();
                Cursor = previous;
                Present();
            }
            return path;
        }

        // ---------------------------------------------------------------- mouse hook
        private void InstallMouseHook()
        {
            if (mouseHook != IntPtr.Zero) return;
            hookProc = HookCallback;
            mouseHook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, hookProc,
                Native.GetModuleHandle(null), 0);
            Log.Write("mouse hook installed=" + (mouseHook != IntPtr.Zero));
        }

        private void UninstallMouseHook()
        {
            if (mouseHook == IntPtr.Zero) return;
            Native.UnhookWindowsHookEx(mouseHook);
            mouseHook = IntPtr.Zero;
            hookProc = null;
        }

        private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode < 0) return Native.CallNextHookEx(mouseHook, nCode, wParam, lParam);

            int msg = wParam.ToInt32();
            Native.MSLLHOOKSTRUCT info = (Native.MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.MSLLHOOKSTRUCT));

            // release of a press we took over: decide before the mode branch,
            // because the toggle may have switched to draw mode already
            if (msg == Native.WM_RBUTTONUP && hookSuppress)
            {
                holdToggleTimer.Stop();
                bool drag = hookDragging;
                bool toggled = hookToggled;
                hookSuppress = false;
                hookDragging = false;
                hookToggled = false;

                if (drag) return Native.CallNextHookEx(mouseHook, nCode, wParam, lParam);
                if (!toggled) PostRightClick(hookTarget, hookDownPoint);
                else Log.Write("hook: hold release suppressed");
                return (IntPtr)1;
            }

            if (drawMode)
            {
                if (msg == Native.WM_MOUSEWHEEL)
                {
                    int delta = (short)((info.mouseData >> 16) & 0xFFFF);
                    AdjustWheel(delta);
                    return (IntPtr)1;
                }
                return Native.CallNextHookEx(mouseHook, nCode, wParam, lParam);
            }

            if ((info.flags & Native.LLMHF_INJECTED) != 0)
                return Native.CallNextHookEx(mouseHook, nCode, wParam, lParam);

            // pass-through: take over the right press. The app below must never
            // see a press whose release we suppress, otherwise the system keeps
            // the right button "down" and every later click is corrupted.
            if (msg == Native.WM_RBUTTONDOWN || msg == Native.WM_RBUTTONDBLCLK)
            {
                if (hookSuppress) return Native.CallNextHookEx(mouseHook, nCode, wParam, lParam);
                Point pt = new Point(info.pt.x, info.pt.y);
                IntPtr target = Native.WindowFromPoint(new Native.POINT(pt.X, pt.Y));
                if (Native.IsTaskbarWindow(target))
                    return Native.CallNextHookEx(mouseHook, nCode, wParam, lParam);

                hookSuppress = true;
                hookDragging = false;
                hookToggled = false;
                hookTarget = target;
                hookDownAt = DateTime.Now;
                hookDownPoint = pt;
                holdToggleTimer.Stop();
                holdToggleTimer.Start();
                Log.Write("hook: down taken over");
                return (IntPtr)1;
            }

            if (msg == Native.WM_MOUSEMOVE && hookSuppress && !hookDragging)
            {
                int dx = info.pt.x - hookDownPoint.X;
                int dy = info.pt.y - hookDownPoint.Y;
                if (dx * dx + dy * dy > 36)
                {
                    // right-drag: hand the press back to the app and let it through
                    hookDragging = true;
                    holdToggleTimer.Stop();
                    PostRightDown(hookTarget, new Point(info.pt.x, info.pt.y));
                }
                return Native.CallNextHookEx(mouseHook, nCode, wParam, lParam);
            }

            return Native.CallNextHookEx(mouseHook, nCode, wParam, lParam);
        }

        private static void PostRightDown(IntPtr hwnd, Point screenPoint)
        {
            if (hwnd == IntPtr.Zero) return;
            Native.POINT p = new Native.POINT(screenPoint.X, screenPoint.Y);
            Native.ScreenToClient(hwnd, ref p);
            IntPtr lp = (IntPtr)((p.y << 16) | (p.x & 0xFFFF));
            Native.PostMessage(hwnd, (uint)Native.WM_RBUTTONDOWN, (IntPtr)0x0002, lp);
        }

        /// <summary>Replays a normal right click to the window that was pressed.</summary>
        private static void PostRightClick(IntPtr hwnd, Point screenPoint)
        {
            if (hwnd == IntPtr.Zero) return;
            Native.POINT p = new Native.POINT(screenPoint.X, screenPoint.Y);
            Native.ScreenToClient(hwnd, ref p);
            IntPtr lp = (IntPtr)((p.y << 16) | (p.x & 0xFFFF));
            Native.PostMessage(hwnd, (uint)Native.WM_RBUTTONDOWN, (IntPtr)0x0002, lp);
            Native.PostMessage(hwnd, (uint)Native.WM_RBUTTONUP, IntPtr.Zero, lp);
            Log.Write("hook: replayed right click to " + hwnd);
        }

        // ---------------------------------------------------------------- hotkeys
        private const int HOTKEY_TOGGLE = 1;
        private const int HOTKEY_CLEAR = 2;
        private const int HOTKEY_SHOT = 3;
        private const int HOTKEY_SETTINGS = 4;
        private const int HOTKEY_COLOR = 5;
        private const int HOTKEY_UNDO = 6;

        public string RegisterHotkeys()
        {
            UnregisterHotkeys();
            bool a = Native.RegisterHotKey(Handle, HOTKEY_TOGGLE, config.Toggle.Modifiers, config.Toggle.VirtualKey);
            bool b = Native.RegisterHotKey(Handle, HOTKEY_CLEAR, config.Clear.Modifiers, config.Clear.VirtualKey);
            bool c = Native.RegisterHotKey(Handle, HOTKEY_SHOT, config.Shot.Modifiers, config.Shot.VirtualKey);
            bool d = Native.RegisterHotKey(Handle, HOTKEY_SETTINGS, config.Settings.Modifiers, config.Settings.VirtualKey);
            bool e = Native.RegisterHotKey(Handle, HOTKEY_COLOR, config.Color.Modifiers, config.Color.VirtualKey);
            bool f = Native.RegisterHotKey(Handle, HOTKEY_UNDO, config.Undo.Modifiers, config.Undo.VirtualKey);
            Log.Write(string.Format("RegisterHotkeys hwnd={0} toggle={1}({2}) clear={3}({4}) shot={5}({6}) settings={7}({8}) color={9}({10}) undo={11}({12})",
                Handle, a, config.Toggle, b, config.Clear, c, config.Shot, d, config.Settings, e, config.Color, f, config.Undo));

            string failed = string.Empty;
            if (!a) failed += config.Toggle.ToString() + " ";
            if (!b) failed += config.Clear.ToString() + " ";
            if (!c) failed += config.Shot.ToString() + " ";
            if (!d) failed += config.Settings.ToString() + " ";
            if (!e) failed += config.Color.ToString() + " ";
            if (!f) failed += config.Undo.ToString() + " ";
            return failed.Trim();
        }

        public void UnregisterHotkeys()
        {
            Native.UnregisterHotKey(Handle, HOTKEY_TOGGLE);
            Native.UnregisterHotKey(Handle, HOTKEY_CLEAR);
            Native.UnregisterHotKey(Handle, HOTKEY_SHOT);
            Native.UnregisterHotKey(Handle, HOTKEY_SETTINGS);
            Native.UnregisterHotKey(Handle, HOTKEY_COLOR);
            Native.UnregisterHotKey(Handle, HOTKEY_UNDO);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_HOTKEY)
            {
                int id = m.WParam.ToInt32();
                Log.Write("WM_HOTKEY id=" + id);
                if (id == HOTKEY_TOGGLE && HotkeyToggle != null) HotkeyToggle(this, EventArgs.Empty);
                else if (id == HOTKEY_CLEAR && HotkeyClear != null) HotkeyClear(this, EventArgs.Empty);
                else if (id == HOTKEY_SHOT && HotkeyShot != null) HotkeyShot(this, EventArgs.Empty);
                else if (id == HOTKEY_SETTINGS && HotkeySettings != null) HotkeySettings(this, EventArgs.Empty);
                else if (id == HOTKEY_COLOR) CycleColor();
                else if (id == HOTKEY_UNDO) Undo();
                return;
            }
            base.WndProc(ref m);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                bgDraw.Dispose();
                bgClear.Dispose();
                badgeBrush.Dispose();
                badgeBorder.Dispose();
                dotRingBrush.Dispose();
                whiteBrush.Dispose();
                badgeFont.Dispose();
                chevronPen.Dispose();
                eraserOuter.Dispose();
                eraserDash.Dispose();
                previewShadow.Dispose();
                previewWhite.Dispose();
                paletteBg.Dispose();
                paletteBorder.Dispose();
                paletteSel.Dispose();
                if (paletteBrushes != null)
                    for (int i = 0; i < paletteBrushes.Length; i++) paletteBrushes[i].Dispose();
                if (crossCursor != null) { crossCursor.Dispose(); crossCursor = null; }
                rightTimer.Dispose();
                previewTimer.Dispose();
                holdToggleTimer.Dispose();
                surface.Dispose();
                if (canvas != null) canvas.Dispose();
            }
            base.Dispose(disposing);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            UnregisterHotkeys();
            UninstallMouseHook();
            base.OnFormClosing(e);
        }
    }
}




















