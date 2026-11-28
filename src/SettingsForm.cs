using System;
using System.Drawing;
using System.Windows.Forms;

namespace InkLayer
{
    internal sealed class SettingsForm : Form
    {
        private enum Target { None, Toggle, Clear, Shot, Settings, Color, Undo }

        private readonly Config live;
        private readonly Config work;
        private Target capturing = Target.None;

        private Button btnToggle;
        private Button btnClear;
        private Button btnShot;
        private Button btnSettings;
        private Button btnColor;
        private Button btnUndo;
        private NumericUpDown numWidth;
        private NumericUpDown numEraser;
        private Label lblStatus;
        private CheckBox chkHide;
        private ComboBox cbColor;
        private ComboBox cbCursor;
        private Label lblMouseHelp;

        public event EventHandler Saved;
        public event EventHandler CaptureStarted;
        public event EventHandler CaptureEnded;

        public SettingsForm(Config cfg)
        {
            live = cfg;
            work = cfg.Clone();

            Text = "InkLayer 设置";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterScreen;
            MaximizeBox = false;
            MinimizeBox = true;
            ClientSize = new Size(500, 572);
            Font = new Font("Microsoft YaHei UI", 9f);
            KeyPreview = true;

            int y = 12;
            AddHotkeyRow("切换绘制 / 穿透", ref btnToggle, Target.Toggle, ref y);
            AddHotkeyRow("一键清空", ref btnClear, Target.Clear, ref y);
            AddHotkeyRow("切换颜色", ref btnColor, Target.Color, ref y);
            AddHotkeyRow("撤销上一笔", ref btnUndo, Target.Undo, ref y);
            AddHotkeyRow("一键截图", ref btnShot, Target.Shot, ref y);
            AddHotkeyRow("打开设置", ref btnSettings, Target.Settings, ref y);

            y += 8;
            Label w1 = new Label();
            w1.Text = "画笔初始粗细";
            w1.SetBounds(20, y + 6, 110, 22);
            Controls.Add(w1);
            numWidth = new NumericUpDown();
            numWidth.Minimum = 1;
            numWidth.Maximum = 12;
            numWidth.Value = Math.Max(1, Math.Min(12, work.PenWidth));
            numWidth.SetBounds(140, y, 70, 24);
            Controls.Add(numWidth);
            Label w1b = new Label();
            w1b.Text = "px（滚轮仍按 7 档跳）";
            w1b.ForeColor = Color.DimGray;
            w1b.SetBounds(216, y + 4, 160, 22);
            Controls.Add(w1b);

            Label w2 = new Label();
            w2.Text = "橡皮初始大小";
            w2.SetBounds(20, y + 40, 100, 22);
            Controls.Add(w2);
            numEraser = new NumericUpDown();
            numEraser.Minimum = 10;
            numEraser.Maximum = 300;
            numEraser.Value = Math.Max(10, Math.Min(300, work.EraserSize));
            numEraser.SetBounds(140, y + 34, 70, 24);
            Controls.Add(numEraser);

            chkHide = new CheckBox();
            chkHide.Text = "穿透时隐藏笔迹";
            chkHide.SetBounds(250, y + 34, 230, 24);
            chkHide.Checked = work.HideInPassThrough;
            Controls.Add(chkHide);
            y += 78;

            Label w3 = new Label();
            w3.Text = "默认颜色";
            w3.SetBounds(20, y + 6, 100, 22);
            Controls.Add(w3);
            cbColor = new ComboBox();
            cbColor.DropDownStyle = ComboBoxStyle.DropDownList;
            cbColor.SetBounds(140, y, 150, 24);
            cbColor.Items.AddRange(new object[] { "黑色", "白色", "红色", "橙色", "黄色", "绿色", "蓝色", "紫色" });
            cbColor.SelectedIndex = Math.Max(0, Math.Min(7, work.ColorIndex));
            Controls.Add(cbColor);

            Label w4 = new Label();
            w4.Text = "光标大小";
            w4.SetBounds(310, y + 6, 70, 22);
            Controls.Add(w4);
            cbCursor = new ComboBox();
            cbCursor.DropDownStyle = ComboBoxStyle.DropDownList;
            cbCursor.SetBounds(384, y, 96, 24);
            cbCursor.Items.AddRange(new object[] { "小", "中", "大" });
            cbCursor.SelectedIndex = Math.Max(0, Math.Min(2, work.CursorSize));
            Controls.Add(cbCursor);
            y += 34;

            lblMouseHelp = new Label();
            lblMouseHelp.SetBounds(20, y, 460, 148);
            lblMouseHelp.ForeColor = Color.FromArgb(60, 60, 60);
            lblMouseHelp.Text =
                "绘制模式下的鼠标操作：\r\n" +
                "    左键按住拖动：画线（松开结束这一笔）\r\n" +
                "    右键单击：撤销刚画的一笔（可连续撤销）\r\n" +
                "    右键按住 0.3 秒后移动：矩形橡皮擦，松开退出（橡皮时滚轮调大小）\r\n" +
                "    右键按住不动 0.7 秒：切换绘制 / 穿透（穿透时也能用）\r\n" +
                "    滚轮上下：按 1/2/3/5/7/9/12 px 七档调画笔粗细\r\n" +
                "    中键单击：循环换色；也可点右上角 ▾ 打开调色板";
            Controls.Add(lblMouseHelp);
            y += 156;

            lblStatus = new Label();
            lblStatus.SetBounds(20, y, 460, 22);
            lblStatus.ForeColor = Color.DimGray;
            lblStatus.Text = "点“修改”后按下组合键，Esc 取消；点“保存”立即生效。";
            Controls.Add(lblStatus);

            Button save = new Button();
            save.Text = "保存";
            save.SetBounds(290, 524, 90, 30);
            save.Click += SaveClick;
            Controls.Add(save);

            Button close = new Button();
            close.Text = "关闭";
            close.SetBounds(390, 524, 90, 30);
            close.Click += delegate { Close(); };
            Controls.Add(close);

            AcceptButton = save;
            CancelButton = close;
            RefreshLabels();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Native.SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
            Native.SetWindowPos(Handle, new IntPtr(-2), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
            Native.SetForegroundWindow(Handle);
        }

        private void AddHotkeyRow(string text, ref Button button, Target target, ref int y)
        {
            Label label = new Label();
            label.Text = text;
            label.SetBounds(20, y + 4, 120, 22);
            Controls.Add(label);

            Button b = new Button();
            b.SetBounds(140, y, 230, 26);
            b.TextAlign = ContentAlignment.MiddleLeft;
            Target t = target;
            b.Click += delegate { BeginCapture(t); };
            Controls.Add(b);
            button = b;

            Button edit = new Button();
            edit.Text = "修改";
            edit.SetBounds(380, y, 90, 26);
            edit.Click += delegate { BeginCapture(t); };
            Controls.Add(edit);

            y += 34;
        }

        private void BeginCapture(Target t)
        {
            capturing = t;
            if (CaptureStarted != null) CaptureStarted(this, EventArgs.Empty);
            lblStatus.Text = "请按下新的快捷键组合（Esc 取消）…";
            lblStatus.ForeColor = Color.RoyalBlue;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (capturing == Target.None) return;
            e.SuppressKeyPress = true;
            e.Handled = true;

            if (e.KeyCode == Keys.Escape)
            {
                capturing = Target.None;
                if (CaptureEnded != null) CaptureEnded(this, EventArgs.Empty);
                lblStatus.Text = "已取消。";
                lblStatus.ForeColor = Color.DimGray;
                return;
            }
            if (e.KeyCode == Keys.ControlKey || e.KeyCode == Keys.ShiftKey || e.KeyCode == Keys.Menu ||
                e.KeyCode == Keys.LWin || e.KeyCode == Keys.RWin)
                return;

            int mods = 0;
            if ((e.Modifiers & Keys.Control) != 0) mods |= 2;
            if ((e.Modifiers & Keys.Alt) != 0) mods |= 1;
            if ((e.Modifiers & Keys.Shift) != 0) mods |= 4;
            Hotkey hk = new Hotkey(mods, e.KeyCode);

            if (capturing == Target.Toggle) work.Toggle = hk;
            else if (capturing == Target.Clear) work.Clear = hk;
            else if (capturing == Target.Shot) work.Shot = hk;
            else if (capturing == Target.Settings) work.Settings = hk;
            else if (capturing == Target.Color) work.Color = hk;
            else if (capturing == Target.Undo) work.Undo = hk;

            capturing = Target.None;
            if (CaptureEnded != null) CaptureEnded(this, EventArgs.Empty);
            lblStatus.Text = "已设置为 " + hk.ToString() + "，点“保存”生效。";
            lblStatus.ForeColor = Color.SeaGreen;
            RefreshLabels();
        }

        private void RefreshLabels()
        {
            btnToggle.Text = work.Toggle.ToString();
            btnClear.Text = work.Clear.ToString();
            btnColor.Text = work.Color.ToString();
            btnUndo.Text = work.Undo.ToString();
            btnShot.Text = work.Shot.ToString();
            btnSettings.Text = work.Settings.ToString();
        }

        private void SaveClick(object sender, EventArgs e)
        {
            work.PenWidth = (int)numWidth.Value;
            work.EraserSize = (int)numEraser.Value;
            work.HideInPassThrough = chkHide.Checked;
            work.ColorIndex = cbColor.SelectedIndex;
            work.CursorSize = cbCursor.SelectedIndex;
            live.CopyFrom(work);
            live.Save();
            lblStatus.Text = "已保存并生效（窗口保持打开，可继续调整）。";
            lblStatus.ForeColor = Color.SeaGreen;
            if (Saved != null) Saved(this, EventArgs.Empty);
        }
    }
}









