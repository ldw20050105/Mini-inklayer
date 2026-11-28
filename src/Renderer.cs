using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace InkLayer
{
    internal abstract class Element
    {
    }

    internal sealed class Stroke : Element
    {
        public List<Point> Points = new List<Point>();
        public Color Color;
        public float Width;

        public Stroke(Color color, float width)
        {
            Color = color;
            Width = width;
        }

        private Rectangle cachedBounds;
        private int cachedCount = -1;
        private Point[] cachedArray;
        private int cachedArrayCount = -1;

        /// <summary>Cached point array for one-call polyline rendering.</summary>
        public Point[] PointArray()
        {
            if (cachedArrayCount == Points.Count) return cachedArray;
            cachedArray = Points.ToArray();
            cachedArrayCount = Points.Count;
            return cachedArray;
        }

        /// <summary>Cached integer bounds; invalidated only when the point count changes.</summary>
        public Rectangle Bounds()
        {
            if (cachedCount == Points.Count) return cachedBounds;
            if (Points.Count == 0)
            {
                cachedBounds = Rectangle.Empty;
                cachedCount = 0;
                return cachedBounds;
            }
            int minX = Points[0].X, maxX = Points[0].X, minY = Points[0].Y, maxY = Points[0].Y;
            for (int i = 1; i < Points.Count; i++)
            {
                Point p = Points[i];
                if (p.X < minX) minX = p.X;
                if (p.X > maxX) maxX = p.X;
                if (p.Y < minY) minY = p.Y;
                if (p.Y > maxY) maxY = p.Y;
            }
            cachedBounds = new Rectangle(minX, minY, maxX - minX + 1, maxY - minY + 1);
            cachedCount = Points.Count;
            return cachedBounds;
        }
    }

    internal sealed class EraseOp : Element
    {
        public List<Point> Points = new List<Point>();
        public int Size;

        public EraseOp(int size)
        {
            Size = size;
        }
    }

    internal static class Renderer
    {
        public static void DrawStroke(Graphics g, Stroke s)
        {
            if (s.Points.Count == 0) return;
            if (s.Points.Count == 1)
            {
                float r = s.Width / 2f;
                using (SolidBrush b = new SolidBrush(s.Color))
                    g.FillEllipse(b, s.Points[0].X - r, s.Points[0].Y - r, s.Width, s.Width);
                return;
            }
            using (Pen pen = new Pen(s.Color, s.Width))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                g.DrawLines(pen, s.PointArray());
            }
        }

        public static void DrawStrokes(Graphics g, List<Stroke> strokes, Rectangle clip)
        {
            for (int i = 0; i < strokes.Count; i++)
            {
                Stroke s = strokes[i];
                Rectangle b = s.Bounds();
                int pad = (int)Math.Ceiling(s.Width) + 2;
                b.Inflate(pad, pad);
                if (!b.IntersectsWith(clip)) continue;
                DrawStroke(g, s);
            }
        }

        public static List<Stroke> Subtract(Stroke s, Rectangle r)
        {
            List<Stroke> result = new List<Stroke>();
            if (s.Points.Count == 0) return result;

            Rectangle b = s.Bounds();
            b.Inflate((int)Math.Ceiling(s.Width) + 2, (int)Math.Ceiling(s.Width) + 2);
            if (!b.IntersectsWith(r))
            {
                result.Add(s);
                return result;
            }

            if (s.Points.Count == 1)
            {
                if (!r.Contains(s.Points[0])) result.Add(s);
                return result;
            }

            List<Point> run = new List<Point>();
            for (int i = 0; i < s.Points.Count - 1; i++)
            {
                Point pa = s.Points[i];
                Point pb = s.Points[i + 1];
                bool aIn = r.Contains(pa);
                bool bIn = r.Contains(pb);
                double t0, t1;
                bool hit = ClipSegment(pa, pb, r, out t0, out t1);

                if (!hit)
                {
                    if (aIn) { Flush(s, run, result); continue; }
                    if (run.Count == 0) run.Add(pa);
                    run.Add(pb);
                    continue;
                }

                if (!aIn)
                {
                    if (run.Count == 0) run.Add(pa);
                    run.Add(Lerp(pa, pb, Math.Max(0.0, t0 - 0.001)));
                    Flush(s, run, result);
                }
                else
                {
                    Flush(s, run, result);
                }

                if (!bIn)
                {
                    run.Add(Lerp(pa, pb, Math.Min(1.0, t1 + 0.001)));
                    run.Add(pb);
                }
            }
            Flush(s, run, result);
            return result;
        }

        private static void Flush(Stroke source, List<Point> run, List<Stroke> output)
        {
            if (run.Count == 0) return;
            Stroke piece = new Stroke(source.Color, source.Width);
            piece.Points.AddRange(run);
            output.Add(piece);
            run.Clear();
        }

        private static Point Lerp(Point a, Point b, double t)
        {
            return new Point(
                (int)Math.Round(a.X + (b.X - a.X) * t),
                (int)Math.Round(a.Y + (b.Y - a.Y) * t));
        }

        /// <summary>Liang-Barsky clip: true when the segment touches the rectangle.</summary>
        private static bool ClipSegment(Point a, Point b, Rectangle r, out double t0, out double t1)
        {
            t0 = 0.0;
            t1 = 1.0;
            double x0 = a.X, y0 = a.Y;
            double dx = b.X - a.X, dy = b.Y - a.Y;
            double[] p = new double[] { -dx, dx, -dy, dy };
            double[] q = new double[] { x0 - r.Left, r.Right - x0, y0 - r.Top, r.Bottom - y0 };
            for (int i = 0; i < 4; i++)
            {
                if (Math.Abs(p[i]) < 1e-9)
                {
                    if (q[i] < 0) return false;
                }
                else
                {
                    double t = q[i] / p[i];
                    if (p[i] < 0)
                    {
                        if (t > t1) return false;
                        if (t > t0) t0 = t;
                    }
                    else
                    {
                        if (t < t0) return false;
                        if (t < t1) t1 = t;
                    }
                }
            }
            return t1 > t0;
        }
    }
}
