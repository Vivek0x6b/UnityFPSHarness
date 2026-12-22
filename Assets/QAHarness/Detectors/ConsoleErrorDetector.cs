using System.Collections.Generic;
using UnityEngine;

namespace QAHarness
{
    // Any error or exception in the Console during play becomes a bug report (one per unique message and script).
    public class ConsoleErrorDetector : IDetector
    {
        readonly Queue<(string message, string stack, LogType type)> pending = new Queue<(string, string, LogType)>();
        readonly HashSet<string> seen = new HashSet<string>();

        public string Name => "ConsoleErrorDetector";

        public void Begin(HarnessContext ctx) => Application.logMessageReceived += OnLog;
        public void End(HarnessContext ctx) => Application.logMessageReceived -= OnLog;

        void OnLog(string message, string stack, LogType type)
        {
            if (type == LogType.Log || type == LogType.Warning) return;
            if (message.StartsWith("[QAHarness]")) return;
            pending.Enqueue((message, stack, type));
        }

        public void Tick(HarnessContext ctx)
        {
            while (pending.Count > 0)
            {
                var (message, stack, type) = pending.Dequeue();
                // The same message can come from different scripts, so the first stack line counts too.
                if (!seen.Add(message + "|" + (stack ?? "").Split('\n')[0])) continue;

                string firstLine = message.Split('\n')[0];
                if (firstLine.Length > 90) firstLine = firstLine.Substring(0, 90) + "...";

                ctx.Report(new BugReport
                {
                    Title = $"{type} in console: {firstLine}",
                    Severity = type == LogType.Exception ? "Critical" : "Major",
                    Category = "Script error",
                    Detector = Name,
                    Expected = "No errors or exceptions during normal play.",
                    Actual = message,
                    ExtraDetails = stack
                });
            }
        }
    }
}
