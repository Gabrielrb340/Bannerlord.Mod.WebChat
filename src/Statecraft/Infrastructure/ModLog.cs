using System;
using System.IO;
using System.Text;
using System.Threading;

namespace Statecraft.Infrastructure
{
    public enum LogLevel
    {
        Debug = 0,
        Info = 1,
        Warning = 2,
        Error = 3,
        None = 4
    }

    /// <summary>
    /// Mod logger. Thread-safe (the AI module in step 5 logs from worker threads).
    /// Writes to Documents\...\Configs\Statecraft\Statecraft.log and, on the main thread,
    /// also to the game's log (rgl_log), which comes with crash reports.
    ///
    /// SECURITY: never pass secrets (API key, Authorization headers) to these methods.
    /// For URLs or payloads that may contain secrets, use <see cref="Redact"/> (step 5).
    /// Logging never throws: failing to write a log must not crash the game.
    /// </summary>
    public static class ModLog
    {
        private const string Prefix = "[Statecraft] ";
        private const long MaxFileBytes = 5 * 1024 * 1024;

        private static readonly object Gate = new object();
        private static string _filePath;
        private static int _mainThreadId = -1;

        /// <summary>Minimum level. Set by the config (step 2); Info until then.</summary>
        public static LogLevel MinLevel { get; set; } = LogLevel.Info;

        public static string FilePath => _filePath;

        /// <summary>Call ONCE, on the main thread, in OnSubModuleLoad.</summary>
        public static void Initialize(string directory)
        {
            _mainThreadId = Thread.CurrentThread.ManagedThreadId;
            try
            {
                Directory.CreateDirectory(directory);
                var path = Path.Combine(directory, "Statecraft.log");
                // Keep one previous log (Statecraft.old.log) so the last session's log can be checked after a crash.
                if (File.Exists(path))
                {
                    var old = Path.Combine(directory, "Statecraft.old.log");
                    if (File.Exists(old)) File.Delete(old);
                    File.Move(path, old);
                }
                _filePath = path;
            }
            catch (Exception)
            {
                _filePath = null; // no file: logs still go to the game's log.
            }
        }

        /// <summary>
        /// Marks the CURRENT thread as the game's main thread. Needed because the game calls OnSubModuleLoad on a
        /// loading thread, not on the one that later runs the menus and the campaign (seen in the log as "[T5]").
        /// Call it from the main menu onward.
        /// </summary>
        public static void MarkMainThread() => _mainThreadId = Thread.CurrentThread.ManagedThreadId;

        public static bool IsEnabled(LogLevel level) => level >= MinLevel && MinLevel != LogLevel.None;

        public static void Debug(string message) => Write(LogLevel.Debug, message, null);
        public static void Info(string message) => Write(LogLevel.Info, message, null);
        public static void Warn(string message, Exception ex = null) => Write(LogLevel.Warning, message, ex);
        public static void Error(string message, Exception ex = null) => Write(LogLevel.Error, message, ex);

        /// <summary>Masks a secret for display: "sk-abc...xyz" -> "sk-a****". Never shows more than 4 characters.</summary>
        public static string Redact(string secret)
        {
            if (string.IsNullOrEmpty(secret)) return "(empty)";
            return secret.Length <= 4 ? "****" : secret.Substring(0, 4) + "****";
        }

        private static void Write(LogLevel level, string message, Exception ex)
        {
            var toFile = IsEnabled(level);
            // The dev panel keeps its own buffer, with every level (filtered in the page), only while enabled.
            if (LogBuffer.Enabled) LogBuffer.Add(level, message, ex, Thread.CurrentThread.ManagedThreadId != _mainThreadId);
            if (!toFile) return;
            try
            {
                var sb = new StringBuilder(128);
                sb.Append('[').Append(DateTime.Now.ToString("HH:mm:ss.fff")).Append("] ");
                sb.Append('[').Append(level.ToString().ToUpperInvariant()).Append("] ");
                var threadId = Thread.CurrentThread.ManagedThreadId;
                if (threadId != _mainThreadId) sb.Append("[T").Append(threadId).Append("] ");
                sb.Append(message);
                if (ex != null) sb.AppendLine().Append(ex);
                var line = sb.ToString();

                if (_filePath != null)
                {
                    lock (Gate)
                    {
                        var info = new FileInfo(_filePath);
                        if (info.Exists && info.Length > MaxFileBytes) File.Delete(_filePath);
                        File.AppendAllText(_filePath, line + Environment.NewLine, Encoding.UTF8);
                    }
                }

                // TaleWorlds.Library.Debug.Print is not documented as thread-safe: only call it from the main thread.
                if (threadId == _mainThreadId && level >= LogLevel.Info)
                {
                    TaleWorlds.Library.Debug.Print(Prefix + line);
                }
            }
            catch (Exception)
            {
                // Swallowed on purpose: see the class remarks.
            }
        }
    }
}
