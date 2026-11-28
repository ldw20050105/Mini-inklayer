using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace InkLayer
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Native.SetProcessDPIAware();
            Log.Reset();
            Log.Write("start args=" + string.Join(",", args));

            if (args.Length > 0 && args[0] == "--selftest")
            {
                SelfTest(args.Length > 1 ? args[1] : "selftest.png");
                return;
            }

            if (args.Length > 0 && args[0] == "--uidemo")
            {
                RunUiDemo(args.Length > 1 ? args[1] : "4");
                return;
            }

            if (args.Length > 0 && args[0] == "--eraserdemo")
            {
                RunEraseDemo();
                return;
            }

            if (args.Length > 0 && args[0] == "--previewdemo")
            {
                Config cfg2 = Config.Load();
                using (OverlayForm form = new OverlayForm(cfg2))
                {
                    form.Show();
                    form.SetDrawMode(true);
                    int w2 = 4;
                    if (args.Length > 1) int.TryParse(args[1], out w2);
                    form.ShowPreviewDemo(w2);
                    System.Threading.Thread.Sleep(6000);
                    form.SetDrawMode(false);
                }
                return;
            }

            if (args.Length > 0 && args[0] == "--bench")
            {
                Config cfgb = Config.Load();
                using (OverlayForm form = new OverlayForm(cfgb))
                {
                    form.Show();
                    form.SetDrawMode(true);
                    form.BenchSetup(200);
                    Log.Write("bench setup done");
                    Log.Write("bench present120=" + form.Bench(120, 0) + "ms");
                    Log.Write("bench redraw40=" + form.Bench(40, 1) + "ms");
                    Log.Write("bench erase10=" + form.Bench(10, 2) + "ms");
                }
                return;
            }

            if (args.Length > 0 && args[0] == "--wheeltest")
            {
                Config cfgw = Config.Load();
                cfgw.PenWidth = 4;
                using (OverlayForm form = new OverlayForm(cfgw))
                {
                    form.Show();
                    form.SetDrawMode(true);
                    Log.Write("wheeltest start pen=4");
                    form.SimulateWheel(1);
                    Log.Write("after up: pen=" + form.PenWidth);
                    form.SimulateWheel(1);
                    Log.Write("after up: pen=" + form.PenWidth);
                    form.SimulateWheel(-1);
                    Log.Write("after down: pen=" + form.PenWidth);
                    form.SimulateWheel(-1);
                    Log.Write("after down: pen=" + form.PenWidth);
                }
                return;
            }

            if (args.Length > 0 && args[0] == "--badgedemo")
            {
                Config cfgb = Config.Load();
                using (OverlayForm form = new OverlayForm(cfgb))
                {
                    form.Show();
                    form.SetDrawMode(true);
                    form.ShowBadgeAt(120, 300);
                    System.Threading.Thread.Sleep(6000);
                }
                return;
            }

            if (args.Length > 0 && args[0] == "--palettedemo")
            {
                Config cfg3 = Config.Load();
                using (OverlayForm form = new OverlayForm(cfg3))
                {
                    form.Show();
                    form.SetDrawMode(true);
                    form.ShowPaletteDemo();
                    System.Threading.Thread.Sleep(6000);
                }
                return;
            }

            if (args.Length > 1 && args[0] == "--cursorpreview")
            {
                OverlayForm.SaveCursorPreviews(args[1]);
                return;
            }

            if (args.Length > 0 && args[0] == "--cursortest")
            {
                Config cfgc = Config.Load();
                using (OverlayForm form = new OverlayForm(cfgc))
                {
                    form.Show();
                    form.SetDrawMode(true);
                    for (int i = 0; i < 3; i++)
                    {
                        cfgc.CursorSize = i;
                        form.ApplyConfig();
                        Log.Write("cursortest applied " + i);
                    }
                }
                return;
            }

            if (args.Length > 0 && args[0] == "--hidetest")
            {
                Config cfgh = Config.Load();
                cfgh.HideInPassThrough = true;
                using (OverlayForm form = new OverlayForm(cfgh))
                {
                    form.Show();
                    form.AddDemoStrokes();
                    form.SetDrawMode(true);
                    Log.Write("hidetest: draw mode (ink visible)");
                    System.Threading.Thread.Sleep(2500);
                    form.SetDrawMode(false);
                    Log.Write("hidetest: pass mode (ink hidden)");
                    System.Threading.Thread.Sleep(2500);
                    form.SetDrawMode(true);
                    Log.Write("hidetest: draw mode again (ink restored)");
                    System.Threading.Thread.Sleep(2500);
                }
                return;
            }

            if (args.Length > 0 && args[0] == "--settingsdemo")
            {
                Config cfg = Config.Load();
                using (SettingsForm form = new SettingsForm(cfg))
                {
                    Timer timer = new Timer();
                    timer.Interval = 5000;
                    timer.Tick += delegate { timer.Stop(); form.Close(); };
                    timer.Start();
                    form.ShowDialog();
                }
                Log.Write("settings demo closed");
                return;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            bool created;
            System.Threading.Mutex mutex = new System.Threading.Mutex(true, "InkLayer_SingleInstance", out created);
            if (!created)
            {
                Log.Write("second instance: already running");
                Application.Run(new SplashForm("已在运行", 1600));
                return;
            }

            Application.Run(new TrayContext());
            GC.KeepAlive(mutex);
        }

        private static void RunEraseDemo()
        {
            Config cfg = Config.Load();
            using (OverlayForm form = new OverlayForm(cfg))
            {
                form.Show();
                form.SetDrawMode(true);
                form.AddDemoStrokes();
                System.Threading.Thread.Sleep(300);
                form.DemoEraseSweep();
                Log.Write("eraserdemo visible after sweep");
                System.Threading.Thread.Sleep(6000);
                form.SetDrawMode(false);
            }
            Log.Write("eraserdemo done");
        }

        private static void RunUiDemo(string widthText)
        {
            Config cfg = Config.Load();
            using (OverlayForm form = new OverlayForm(cfg))
            {
                form.Show();
                int width = 4;
                int.TryParse(widthText, out width);
                form.SetDrawMode(true);
                form.SetPenWidth(width);
                form.AddDemoStrokes();
                Log.Write("uidemo visible, waiting");
                System.Threading.Thread.Sleep(6000);
                string shot = form.TakeScreenshot();
                Log.Write("uidemo shot=" + shot);
                form.SetDrawMode(false);
                System.Threading.Thread.Sleep(300);
            }
            Log.Write("uidemo done");
        }

        private static void SelfTest(string path)
        {
            int w = 960, h = 540;
            List<Stroke> strokes = new List<Stroke>();

            Stroke a = new Stroke(Color.FromArgb(30, 30, 30), 5f);
            for (int x = 40; x <= 420; x += 4) a.Points.Add(new Point(x, 120 + (int)(40 * Math.Sin(x / 40.0))));
            strokes.Add(a);

            Stroke b = new Stroke(Color.FromArgb(220, 30, 30), 8f);
            b.Points.Add(new Point(60, 260));
            b.Points.Add(new Point(880, 260));
            strokes.Add(b);

            Stroke c = new Stroke(Color.FromArgb(30, 110, 230), 14f);
            c.Points.Add(new Point(120, 330));
            c.Points.Add(new Point(300, 430));
            c.Points.Add(new Point(520, 330));
            strokes.Add(c);

            // eraser test: cut the red line in the middle
            EraseOp er = new EraseOp(70);
            for (int x = 430; x <= 530; x += 10) er.Points.Add(new Point(x, 260));
            for (int k = 0; k < er.Points.Count; k++)
            {
                Rectangle r = new Rectangle(er.Points[k].X - er.Size / 2, er.Points[k].Y - er.Size / 2, er.Size, er.Size);
                List<Stroke> next = new List<Stroke>();
                for (int i = 0; i < strokes.Count; i++) next.AddRange(Renderer.Subtract(strokes[i], r));
                strokes = next;
            }

            using (Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.FromArgb(255, 246, 246, 246));
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    Renderer.DrawStrokes(g, strokes, new Rectangle(0, 0, w, h));
                }
                for (int i = 0; i < strokes.Count; i++)
                {
                    Stroke st = strokes[i];
                    Console.WriteLine("stroke " + i + " pts=" + st.Points.Count +
                        " first=" + st.Points[0] + " last=" + st.Points[st.Points.Count - 1]);
                }
                bmp.Save(path, ImageFormat.Png);
            }
            Console.WriteLine("selftest -> " + Path.GetFullPath(path) + "  strokes=" + strokes.Count);
        }
    }
}


