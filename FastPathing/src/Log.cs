using System;
using System.IO;
using System.Text;

namespace FastPathing
{
    internal static class Log
    {
        private static string _path;
        private static readonly object _gate = new object();

        public static void Setup(string modDir)
        {
            try
            {
                _path = Path.Combine(modDir, "FastPathing.log");
                File.WriteAllText(_path, $"FastPathing {DateTime.Now:u}{Environment.NewLine}");
            }
            catch { _path = null; }
        }

        public static void Info(string msg) => Write("INFO ", msg);

        public static void Debug(string msg)
        {
            if (Core.Settings != null && Core.Settings.Debug) Write("DEBUG", msg);
        }

        public static void Error(string msg, Exception e = null)
        {
            Write("ERROR", e == null ? msg : msg + Environment.NewLine + e);
            UnityEngine.Debug.LogError("[FastPathing] " + msg + (e == null ? "" : Environment.NewLine + e));
        }

        private static void Write(string level, string msg)
        {
            if (_path == null) return;
            try
            {
                lock (_gate)
                    File.AppendAllText(_path, $"{DateTime.Now:HH:mm:ss.fff} {level} {msg}{Environment.NewLine}", Encoding.UTF8);
            }
            catch { }
        }
    }
}
