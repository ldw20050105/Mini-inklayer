using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace InkLayer
{
    internal sealed class TrayContext : ApplicationContext
    {
        private readonly Config config;
        private readonly OverlayForm overlay;
        private NotifyIcon tray;
        private ToolStripMenuItem modeItem;
        private Icon iconIdle;
        private Icon iconDraw;
        private bool exiting;
        private SplashForm splash;

        public TrayContext()
        {
            config = Config.Load();
            overlay = new OverlayForm(config);

            overlay.HotkeyToggle += delegate { overlay.ToggleDrawMode(); SyncTray(); };
            overlay.HotkeyClear += delegate { overlay.ClearAll(); };
            overlay.HotkeyShot += delegate { DoScreenshot(); };
            overlay.HotkeySettings += delegate { ShowSettings(); };
            overlay.ModeChanged += delegate { SyncTray(); };

            BuildTray();
            overlay.Show();
            overlay.InitializePassive();
            splash = new SplashForm();
            splash.Show();
            string failed = overlay.RegisterHotkeys();
            SyncTray();
            if (failed.Length > 0)
                tray.ShowBalloonTip(5000, "部分快捷键被占用",
                    "注册失败：" + failed + "\n请右键托盘图标 → 设置快捷键，换一个组合。", ToolTipIcon.Warning);

            tray.ShowBalloonTip(3500, "InkLayer 已启动",
                "切换绘制：" + config.Toggle.ToString() + "\n清空：" + config.Clear.ToString() +
                "\n截图：" + config.Shot.ToString(), ToolTipIcon.Info);
        }

        private void BuildTray()
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Font = new Font("Microsoft YaHei UI", 9f);

            modeItem = new ToolStripMenuItem("进入绘制模式");
            modeItem.Click += delegate { overlay.ToggleDrawMode(); SyncTray(); };
            menu.Items.Add(modeItem);
            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem clear = new ToolStripMenuItem("清空笔迹");
            clear.Click += delegate { overlay.ClearAll(); };
            menu.Items.Add(clear);

            ToolStripMenuItem shot = new ToolStripMenuItem("截图（背景+笔迹）");
            shot.Click += delegate { DoScreenshot(); };
            menu.Items.Add(shot);

            ToolStripMenuItem settings = new ToolStripMenuItem("设置快捷键…");
            settings.Click += delegate { ShowSettings(); };
            menu.Items.Add(settings);
            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem copyLog = new ToolStripMenuItem("复制诊断日志");
            copyLog.Click += delegate
            {
                try { Clipboard.SetText(Log.Tail(400)); }
                catch { }
            };
            menu.Items.Add(copyLog);

            ToolStripMenuItem openLog = new ToolStripMenuItem("打开日志文件夹");
            openLog.Click += delegate
            {
                try { Process.Start("explorer.exe", "/select,\"" + Log.FilePath + "\""); }
                catch { }
            };
            menu.Items.Add(openLog);
            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem exit = new ToolStripMenuItem("退出");
            exit.Click += delegate { ExitApp(); };
            menu.Items.Add(exit);

            tray = new NotifyIcon();
            iconIdle = BuildIcon(Color.FromArgb(90, 90, 90));
            iconDraw = BuildIcon(Color.FromArgb(220, 40, 40));
            tray.Icon = iconIdle;
            tray.Text = "InkLayer 屏幕画笔（已挂起）";
            tray.ContextMenuStrip = menu;
            tray.Visible = true;
            tray.DoubleClick += delegate { overlay.ToggleDrawMode(); SyncTray(); };
        }

        private void SyncTray()
        {
            bool draw = overlay.DrawMode;
            tray.Text = draw ? "InkLayer：绘制中（" + config.Toggle.ToString() + " 切回）" : "InkLayer：穿透中（" + config.Toggle.ToString() + " 开始绘制）";
            modeItem.Text = draw ? "退出绘制模式" : "进入绘制模式";
            tray.Icon = draw ? iconDraw : iconIdle;
        }

        private static Icon BuildIcon(Color color)
        {
            using (Bitmap bmp = new Bitmap(32, 32))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (SolidBrush body = new SolidBrush(color))
                {
                    Point[] pts = new Point[]
                    {
                        new Point(7, 25), new Point(10, 17), new Point(21, 6),
                        new Point(26, 11), new Point(15, 22)
                    };
                    g.FillPolygon(body, pts);
                }
                using (SolidBrush tip = new SolidBrush(Color.FromArgb(40, 40, 40)))
                    g.FillEllipse(tip, 5, 23, 6, 6);
                IntPtr h = bmp.GetHicon();
                return Icon.FromHandle(h);
            }
        }

        private void DoScreenshot()
        {
            try
            {
                string path = overlay.TakeScreenshot();
                if (path != null && tray != null)
                    tray.ShowBalloonTip(2500, "已保存截图", path + "\n（同时已复制到剪贴板）", ToolTipIcon.Info);
            }
            catch (Exception ex)
            {
                if (tray != null) tray.ShowBalloonTip(3000, "截图失败", ex.Message, ToolTipIcon.Error);
            }
        }

        private SettingsForm settingsForm;

        private void ShowSettings()
        {
            if (settingsForm != null && !settingsForm.IsDisposed)
            {
                if (settingsForm.WindowState == FormWindowState.Minimized)
                    settingsForm.WindowState = FormWindowState.Normal;
                settingsForm.Activate();
                return;
            }
            settingsForm = new SettingsForm(config);
            settingsForm.CaptureStarted += delegate { overlay.UnregisterHotkeys(); };
            settingsForm.CaptureEnded += delegate { overlay.RegisterHotkeys(); };
            settingsForm.Saved += delegate
            {
                overlay.ApplyConfig();
                string failed = overlay.RegisterHotkeys();
                SyncTray();
                if (failed.Length > 0)
                    tray.ShowBalloonTip(5000, "部分快捷键被占用",
                        "注册失败：" + failed, ToolTipIcon.Warning);
            };
            settingsForm.FormClosed += delegate
            {
                settingsForm = null;
                string failed = overlay.RegisterHotkeys();
                SyncTray();
                if (failed.Length > 0)
                    tray.ShowBalloonTip(5000, "部分快捷键被占用",
                        "注册失败：" + failed, ToolTipIcon.Warning);
            };
            settingsForm.Show();
            settingsForm.Activate();
        }

        private void ExitApp()
        {
            if (exiting) return;
            exiting = true;
            try
            {
                overlay.UnregisterHotkeys();
                overlay.Hide();
                overlay.Close();
            }
            catch { }
            if (tray != null) { tray.Visible = false; tray.Dispose(); }
            ExitThread();
        }
    }
}

