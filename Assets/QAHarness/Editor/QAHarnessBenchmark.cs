using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace QAHarness.EditorTools
{
    // Runs every agent once on the same planted bugs, then writes one comparison table.
    [InitializeOnLoad]
    public static class QAHarnessBenchmark
    {
        const string QueueKey = "QAHarness.BenchQueue";
        const string ActiveKey = "QAHarness.BenchActive";
        const float Seconds = 180f;

        static QAHarnessBenchmark()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        [MenuItem("QA Harness/Run Benchmark (all bots, about 12 min, uses OpenAI credit)", priority = 40)]
        static void Begin()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[QAHarness] Stop Play mode first."); return; }
            var order = new[] { AgentKind.Monkey, AgentKind.Hunter, AgentKind.Rules, AgentKind.AI };
            SessionState.SetString(QueueKey, string.Join(",", order.Select(k => ((int)k).ToString())));
            SessionState.SetString(QAHarnessBootstrap.BenchRowsKey, "");
            SessionState.SetBool(ActiveKey, true);
            Next();
        }

        static void Next()
        {
            var queue = SessionState.GetString(QueueKey, "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            if (queue.Length == 0) { Finish("complete"); return; }
            SessionState.SetString(QueueKey, string.Join(",", queue.Skip(1)));
            SessionState.SetBool(QAHarnessBootstrap.CompletedKey, false);
            QAHarnessMenu.Run(1234, (AgentKind)int.Parse(queue[0]), Seconds, true);
        }

        static void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (change != PlayModeStateChange.EnteredEditMode || !SessionState.GetBool(ActiveKey, false)) return;
            if (SessionState.GetBool(QAHarnessBootstrap.CompletedKey, false)) EditorApplication.delayCall += Next;
            else Finish("stopped early");
        }

        static void Finish(string state)
        {
            SessionState.SetBool(ActiveKey, false);
            string dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "QAReports");
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, "BENCHMARK_" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss") + ".md");
            File.WriteAllText(file,
                $"# QA Harness benchmark ({state})\n\n" +
                "Same level, same planted bugs, one run per agent. God mode on.\n" +
                "Reached = the agent walked into the bug. Caught = the right detector reported it.\n\n" +
                "| Agent | Time played | Level covered | Bugs reached | Bugs caught | Other reports to check | Ended because |\n" +
                "|---|---|---|---|---|---|---|\n" +
                SessionState.GetString(QAHarnessBootstrap.BenchRowsKey, ""));
            Debug.Log($"[QAHarness] BENCHMARK {state}: {file}");
            EditorUtility.RevealInFinder(file);
        }
    }
}
