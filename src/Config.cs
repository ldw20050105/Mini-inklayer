using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace InkLayer
{
    internal struct Hotkey
    {
        public int Modifiers;
        public Keys Key;

        public Hotkey(int modifiers, Keys key) { Modifiers = modifiers; Key = key; }

        public bool IsEmpty { get { return Key == Keys.None; } }

        public static Hotkey Parse(string text, Hotkey fallback)
        {
            if (string.IsNullOrEmpty(text)) return fallback;
            int mods = 0;
            Keys key = Keys.None;
            string[] parts = text.Split('+');
            for (int i = 0; i < parts.Length; i++)
            {
                string p = parts[i].Trim();
                if (p.Length == 0) continue;
                string lower = p.ToLowerInvariant();
                if (lower == "ctrl" || lower == "control") mods |= 2;
                else if (lower == "alt") mods |= 1;
                else if (lower == "shift") mods |= 4;
                else if (lower == "win" || lower == "windows") mods |= 8;
                else
                {
                    try { key = (Keys)Enum.Parse(typeof(Keys), p, true); }
                    catch { key = Keys.None; }
                }
            }
            if (key == Keys.None) return fallback;
            return new Hotkey(mods, key);
        }

        public override string ToString()
        {
            if (Key == Keys.None) return "（未设置）";
            List<string> parts = new List<string>();
            if ((Modifiers & 2) != 0) parts.Add("Ctrl");
            if ((Modifiers & 1) != 0) parts.Add("Alt");
            if ((Modifiers & 4) != 0) parts.Add("Shift");
            if ((Modifiers & 8) != 0) parts.Add("Win");
            parts.Add(Key.ToString());
            return string.Join("+", parts.ToArray());
        }

        public int VirtualKey { get { return (int)Key; } }
    }

    internal sealed class Config
    {
        public Hotkey Toggle = new Hotkey(0, Keys.F8);
        public Hotkey Clear = new Hotkey(6, Keys.X);
        public Hotkey Shot = new Hotkey(6, Keys.A);
        public Hotkey Settings = new Hotkey(6, Keys.O);
        public Hotkey Color = new Hotkey(6, Keys.C);
        public Hotkey Undo = new Hotkey(6, Keys.Z);
        public int PenWidth = 3;
        public int EraserSize = 60;
        public bool HideInPassThrough = true;
        public int ColorIndex = 0;
        public int CursorSize = 1;
        public int FormatVersion = 1;

        // gesture bound to each action:
        // 0 none, 1 middle click, 2 right click, 3 right hold, 4 side button 1, 5 side button 2
        public int MouseColor = 1;
        public int MouseUndo = 2;
        public int MouseClear = 0;
        public int MouseShot = 0;
        public int MouseEraser = 3;

        // badge position; -1 means the default top-right corner
        public int BadgeX = -1;
        public int BadgeY = -1;

        private static string Dir
        {
            get
            {
                string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "InkLayer");
                if (!Directory.Exists(d)) Directory.CreateDirectory(d);
                return d;
            }
        }

        private static string FilePath { get { return Path.Combine(Dir, "config.ini"); } }

        public static Config Load()
        {
            Config c = new Config();
            try
            {
                if (!File.Exists(FilePath)) return c;
                foreach (string raw in File.ReadAllLines(FilePath, Encoding.UTF8))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#")) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = line.Substring(0, eq).Trim();
                    string v = line.Substring(eq + 1).Trim();
                    if (k == "Toggle") c.Toggle = Hotkey.Parse(v, c.Toggle);
                    else if (k == "Clear") c.Clear = Hotkey.Parse(v, c.Clear);
                    else if (k == "Shot") c.Shot = Hotkey.Parse(v, c.Shot);
                    else if (k == "Settings") c.Settings = Hotkey.Parse(v, c.Settings);
                    else if (k == "Color") c.Color = Hotkey.Parse(v, c.Color);
                    else if (k == "Undo") c.Undo = Hotkey.Parse(v, c.Undo);
                    else if (k == "PenWidth") { int n; if (int.TryParse(v, out n)) c.PenWidth = Math.Max(1, Math.Min(40, n)); }
                    else if (k == "EraserSize") { int n; if (int.TryParse(v, out n)) c.EraserSize = Math.Max(10, Math.Min(300, n)); }
                    else if (k == "MouseColor") { int n; if (int.TryParse(v, out n)) c.MouseColor = n; }
                    else if (k == "MouseUndo") { int n; if (int.TryParse(v, out n)) c.MouseUndo = n; }
                    else if (k == "MouseClear") { int n; if (int.TryParse(v, out n)) c.MouseClear = n; }
                    else if (k == "MouseShot") { int n; if (int.TryParse(v, out n)) c.MouseShot = n; }
                    else if (k == "MouseEraser") { int n; if (int.TryParse(v, out n)) c.MouseEraser = n; }
                    else if (k == "BadgeX") { int n; if (int.TryParse(v, out n)) c.BadgeX = n; }
                    else if (k == "HideInPassThrough") c.HideInPassThrough = v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase);
                    else if (k == "ColorIndex") { int n; if (int.TryParse(v, out n)) c.ColorIndex = n; }
                    else if (k == "CursorSize") { int n; if (int.TryParse(v, out n)) c.CursorSize = n; }
                    else if (k == "FormatVersion") { int n; if (int.TryParse(v, out n)) c.FormatVersion = n; }
                    else if (k == "BadgeY") { int n; if (int.TryParse(v, out n)) c.BadgeY = n; }
                }
            }
            catch { }

            // v2 changed the default: leaving draw mode hides the ink
            if (c.FormatVersion < 2) c.HideInPassThrough = true;
            // v3 changed the default cursor size to medium
            if (c.FormatVersion < 3) c.CursorSize = 1;
            if (c.FormatVersion < 3) c.FormatVersion = 3;
            return c;
        }

        public Config Clone()
        {
            Config c = new Config();
            c.CopyFrom(this);
            return c;
        }

        public void CopyFrom(Config o)
        {
            Toggle = o.Toggle;
            Clear = o.Clear;
            Shot = o.Shot;
            Settings = o.Settings;
            Color = o.Color;
            Undo = o.Undo;
            PenWidth = o.PenWidth;
            EraserSize = o.EraserSize;
            MouseColor = o.MouseColor;
            MouseUndo = o.MouseUndo;
            MouseClear = o.MouseClear;
            MouseShot = o.MouseShot;
            MouseEraser = o.MouseEraser;
            BadgeX = o.BadgeX;
            HideInPassThrough = o.HideInPassThrough;
            ColorIndex = o.ColorIndex;
            CursorSize = o.CursorSize;
            FormatVersion = o.FormatVersion;
            BadgeY = o.BadgeY;
        }

        public void Save()
        {
            try
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("# InkLayer 配置");
                sb.AppendLine("Toggle=" + Toggle.ToString());
                sb.AppendLine("Clear=" + Clear.ToString());
                sb.AppendLine("Shot=" + Shot.ToString());
                sb.AppendLine("Settings=" + Settings.ToString());
                sb.AppendLine("Color=" + Color.ToString());
                sb.AppendLine("Undo=" + Undo.ToString());
                sb.AppendLine("PenWidth=" + PenWidth.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("EraserSize=" + EraserSize.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("MouseColor=" + MouseColor.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("MouseUndo=" + MouseUndo.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("MouseClear=" + MouseClear.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("MouseShot=" + MouseShot.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("MouseEraser=" + MouseEraser.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("HideInPassThrough=" + (HideInPassThrough ? "1" : "0"));
                sb.AppendLine("ColorIndex=" + ColorIndex.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("CursorSize=" + CursorSize.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("FormatVersion=3");
                sb.AppendLine("BadgeX=" + BadgeX.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("BadgeY=" + BadgeY.ToString(CultureInfo.InvariantCulture));
                File.WriteAllText(FilePath, sb.ToString(), Encoding.UTF8);
            }
            catch { }
        }
    }
}





