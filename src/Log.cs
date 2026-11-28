using System;
using System.IO;
using System.Text;

namespace InkLayer
{
    internal static class Log
    {
        private static readonly string PathName = ResolvePath();

        private static string ResolvePath()
        {
            string temp = Environment.GetEnvironmentVariable("TEMP");
            if (string.IsNullOrEmpty(temp)) temp = Path.GetTempPath();
            string[] candidates = new string[]
            {
                Path.Combine(temp, "inklayer.log"),
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "inklayer.log")
            };
            for (int i = 0; i < candidates.Length; i++)
            {
                try { File.AppendAllText(candidates[i], string.Empty); return candidates[i]; }
                catch { }
            }
            return candidates[candidates.Length - 1];
        }

        public static string FilePath { get { return PathName; } }

        public static string Tail(int maxLines)
        {
            try
            {
                if (!File.Exists(PathName)) return "(还没有日志：" + PathName + ")";
                string[] lines = File.ReadAllLines(PathName);
                int start = Math.Max(0, lines.Length - maxLines);
                StringBuilder sb = new StringBuilder();
                for (int i = start; i < lines.Length; i++) sb.AppendLine(lines[i]);
                return sb.ToString();
            }
            catch (Exception ex)
            {
                return "(日志读取失败：" + ex.Message + ")";
            }
        }

        public static void Reset()
        {
            try { if (File.Exists(PathName)) File.Delete(PathName); } catch { }
        }

        private static readonly object Gate = new object();

        public static void Write(string message)
        {
            try
            {
                lock (Gate)
                {
                    File.AppendAllText(PathName,
                        DateTime.Now.ToString("HH:mm:ss.fff") + "  " + message + Environment.NewLine);
                }
            }
            catch { }
        }
    }
}


