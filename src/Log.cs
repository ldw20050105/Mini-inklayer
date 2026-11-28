using System;
using System.IO;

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

        public static void Reset()
        {
            try { if (File.Exists(PathName)) File.Delete(PathName); } catch { }
        }

        public static void Write(string message)
        {
            try
            {
                File.AppendAllText(PathName,
                    DateTime.Now.ToString("HH:mm:ss.fff") + "  " + message + Environment.NewLine);
            }
            catch { }
        }
    }
}
