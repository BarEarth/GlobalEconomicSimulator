using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace GES.Diagnostics
{
    public enum GESLogLevel { Info, Warning, Error }

    [Serializable]
    public sealed class GESLogEntry
    {
        public string timestamp;
        public GESLogLevel level;
        public string source;
        public string message;
        public string stackTrace;
        public string period;
        public int stage;
    }

    /// <summary>Runtime diagnostic buffer. Captures Unity logs and writes a bounded rolling text log.</summary>
    public sealed class GESRuntimeLog : MonoBehaviour
    {
        private const int MaxEntries = 500;
        private static readonly List<GESLogEntry> entries = new List<GESLogEntry>();
        private static readonly object gate = new object();
        private static GESRuntimeLog instance;
        private string logPath;
        public static event Action OnChanged;
        public static GESRuntimeLog Instance { get { return instance; } }

        public static GESLogEntry[] Snapshot()
        {
            lock (gate) return entries.ToArray();
        }

        public static void Info(string source, string message, string period = "", int stage = 0)
        { Add(GESLogLevel.Info, source, message, "", period, stage); }

        public static void Warning(string source, string message, string period = "", int stage = 0)
        { Add(GESLogLevel.Warning, source, message, "", period, stage); }

        public static void Error(string source, string message, string stack = "", string period = "", int stage = 0)
        { Add(GESLogLevel.Error, source, message, stack, period, stage); }

        private void Awake()
        {
            if (instance != null && instance != this) { Destroy(this); return; }
            instance = this;
            logPath = Path.Combine(Application.persistentDataPath, "GES", "Logs", "ges-runtime.log");
            Application.logMessageReceived += HandleUnityLog;
            Info("Diagnostics", "GES 자체 로그 시스템 시작. 로그 파일: " + logPath);
        }

        private void OnDestroy()
        {
            if (instance != this) return;
            Application.logMessageReceived -= HandleUnityLog;
            instance = null;
        }

        private void HandleUnityLog(string condition, string stackTrace, LogType type)
        {
            if (condition != null && condition.StartsWith("[GES-LOG-INTERNAL]")) return;
            GESLogLevel level = type == LogType.Error || type == LogType.Exception || type == LogType.Assert
                ? GESLogLevel.Error : type == LogType.Warning ? GESLogLevel.Warning : GESLogLevel.Info;
            Add(level, "Unity", condition, stackTrace, "", 0);
        }

        private static void Add(GESLogLevel level, string source, string message, string stack, string period, int stage)
        {
            var entry = new GESLogEntry {
                timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff"),
                level = level, source = source ?? "GES", message = message ?? "",
                stackTrace = stack ?? "", period = period ?? "", stage = stage
            };
            lock (gate)
            {
                entries.Add(entry);
                if (entries.Count > MaxEntries) entries.RemoveRange(0, entries.Count - MaxEntries);
            }
            if (instance != null) instance.AppendFile(entry);
            Action changed = OnChanged;
            if (changed != null) changed();
        }

        private void AppendFile(GESLogEntry entry)
        {
            try
            {
                string dir = Path.GetDirectoryName(logPath);
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                string line = string.Format("{0} [{1}] [{2}] {3}{4}",
                    entry.timestamp, entry.level.ToString().ToUpperInvariant(), entry.source,
                    entry.period == "" ? "" : "[" + entry.period + "] ", entry.message);
                if (!string.IsNullOrEmpty(entry.stackTrace)) line += Environment.NewLine + entry.stackTrace;
                File.AppendAllText(logPath, line + Environment.NewLine, Encoding.UTF8);
                FileInfo info = new FileInfo(logPath);
                if (info.Length > 2 * 1024 * 1024)
                {
                    string old = logPath + ".old";
                    if (File.Exists(old)) File.Delete(old);
                    File.Move(logPath, old);
                }
            }
            catch (Exception ex) { Debug.LogWarning("[GES-LOG-INTERNAL] Log file write failed: " + ex.Message); }
        }
    }
}
