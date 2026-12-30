using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

internal static class ButtonTiming {
    const string Marker = "button-timing.local";
    const int MaxBytes = 128 * 1024;
    static readonly HashSet<string> Events = new HashSet<string>(StringComparer.Ordinal) {
        "background-stop", "empty-lookup", "result-lookup",
        "radio-up", "radio-down", "clear-wait", "clear-miss", "no-editor", "empty",
        "link-retry", "link-reply", "link-error", "audio-lost", "device-conflict",
        "editor-changed", "result-timeout", "tab-blocked", "stop-cache", "stop-lookup",
        "focus-change", "focus-lookup", "full-lookup",
        "plus-in", "minus-in", "center-in", "plus", "minus", "center", "start", "stop", "cancel", "clear", "send", "tab",
        "queued", "retry", "timeout", "ignored", "error", "next", "previous", "f8",
        "ready", "reconnect", "restore", "mirror", "duplicate", "interrupted", "inactive",
        "ambiguous", "miss", "cache", "online", "offline", "filtered", "pending", "blocked"
    };
    static readonly Queue<string> Pending = new Queue<string>();
    static string directory;
    static bool draining;

    internal static void Enable(string folder) {
        string selected = null;
        try {
            if(!String.IsNullOrWhiteSpace(folder) && File.Exists(Path.Combine(folder, Marker)))
                selected = Path.GetFullPath(folder);
        } catch(Exception) { }
        lock(Pending) {
            directory = selected;
            Pending.Clear();
        }
    }

    internal static void Write(string code, long ms=0) {
        lock(Pending) {
            if(directory == null || Pending.Count >= 256 || ms < 0 || !Events.Contains(code)) return;
            try {
                Pending.Enqueue(String.Format(CultureInfo.InvariantCulture,
                    "{0:yyyy-MM-ddTHH:mm:ss.fffZ} {1} {2}ms\r\n", DateTime.UtcNow, code, ms));
                if(!draining) draining = ThreadPool.QueueUserWorkItem(Drain);
            } catch(Exception) { }
            if(!draining) Pending.Clear();
        }
    }

    // One writer preserves event order. No filesystem call holds the queue lock.
    static void Drain(object state) {
        while(true) {
            string folder;
            string[] lines;
            lock(Pending) {
                if(Pending.Count == 0) { draining = false; return; }
                folder = directory;
                lines = Pending.ToArray();
                Pending.Clear();
            }
            try {
                if(!File.Exists(Path.Combine(folder, Marker))) continue;
                byte[] bytes = Encoding.ASCII.GetBytes(String.Concat(lines));
                using(var file = new FileStream(Path.Combine(folder, "button-timing.log"),
                        FileMode.OpenOrCreate, FileAccess.Write, FileShare.Read)) {
                    if(file.Length + bytes.Length > MaxBytes) file.SetLength(0);
                    file.Position = file.Length;
                    file.Write(bytes, 0, bytes.Length);
                }
            } catch(Exception) { } // Diagnostics must not stop headset control.
        }
    }
}
