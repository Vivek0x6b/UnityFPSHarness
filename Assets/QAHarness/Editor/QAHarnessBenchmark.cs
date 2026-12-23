using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace QAHarness.EditorTools
{
    // Runs several agents on the same planted bugs and writes one comparison table.
    // Each seed moves the planted bugs, so a result does not depend on one lucky layout.
    [InitializeOnLoad]
    public static class QAHarnessBenchmark
    {
        const string QueueKey = "QAHarness.BenchQueue";
        const string ActiveKey = "QAHarness.BenchActive";
        const string SecondsKey = "QAHarness.BenchSeconds";

        public static bool Running => SessionState.GetBool(ActiveKey, false);
        static float Seconds => SessionState.GetFloat(SecondsKey, 180f);

        static QAHarnessBenchmark()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        [MenuItem("QA Harness/Run Benchmark, 1 seed (12 min, uses OpenAI credit)", priority = 40)]
        static void Quick() => Begin(new[] { 1234 }, true, 180f);

        [MenuItem("QA Harness/Run Benchmark, 5 seeds (50 min, uses OpenAI credit)", priority = 41)]
        static void Full() => Begin(new[] { 101, 202, 303, 404, 505 }, false, 180f);

        [MenuItem("QA Harness/Run Long Benchmark, 3 seeds, 10 min each (95 min, uses OpenAI credit)", priority = 42)]
        static void Long() => Begin(new[] { 101, 202, 303 }, false, 600f);

        static void Begin(int[] seeds, bool includeHunter, float seconds)
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[QAHarness] Stop Play mode first."); return; }
            var agents = new List<AgentKind> { AgentKind.Monkey, AgentKind.Rules, AgentKind.AI };
            if (includeHunter) agents.Add(AgentKind.Hunter);

            SessionState.SetString(QueueKey, string.Join(",", seeds.SelectMany(s => agents.Select(a => $"{(int)a}:{s}"))));
            SessionState.SetString(QAHarnessBootstrap.BenchRowsKey, "");
            SessionState.SetFloat(SecondsKey, seconds);
            SessionState.SetBool(ActiveKey, true);
            Next();
        }

        static void Next()
        {
            var queue = SessionState.GetString(QueueKey, "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            if (queue.Length == 0) { Finish("complete"); return; }
            SessionState.SetString(QueueKey, string.Join(",", queue.Skip(1)));
            SessionState.SetBool(QAHarnessBootstrap.CompletedKey, false);
            var job = queue[0].Split(':');
            QAHarnessMenu.Run(int.Parse(job[1]), (AgentKind)int.Parse(job[0]), Seconds, true);
        }

        static void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (change != PlayModeStateChange.EnteredEditMode || !SessionState.GetBool(ActiveKey, false)) return;
            if (SessionState.GetBool(QAHarnessBootstrap.CompletedKey, false)) EditorApplication.delayCall += Next;
            else Finish("stopped early");
        }

        class Row
        {
            public string Agent, Seed, Reason, Types;
            public int Seconds, Reached, Caught, Total, Other;
            public float Coverage;

            public static Row Parse(string line)
            {
                var c = line.Split(';');
                return new Row
                {
                    Agent = c[0], Seed = c[1], Seconds = int.Parse(c[2]),
                    Coverage = float.Parse(c[3], CultureInfo.InvariantCulture),
                    Reached = int.Parse(c[4]), Caught = int.Parse(c[5]), Total = int.Parse(c[6]), Other = int.Parse(c[7]),
                    Reason = c[8], Types = c[9]
                };
            }
        }

        static void Finish(string state)
        {
            SessionState.SetBool(ActiveKey, false);
            var rows = SessionState.GetString(QAHarnessBootstrap.BenchRowsKey, "")
                .Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(Row.Parse).ToList();

            var sb = new StringBuilder();
            sb.AppendLine($"# QA Harness benchmark ({state})");
            sb.AppendLine();
            sb.AppendLine($"{Seconds:0} seconds per run, god mode on. For each seed, every agent gets the same planted bugs in the same places.");
            sb.AppendLine("Reached = the agent walked into the bug. Caught = the right detector reported it.");
            sb.AppendLine();
            sb.AppendLine("## Averages");
            sb.AppendLine("| Agent | Runs | Level covered (lowest to highest) | Bugs reached | Bugs caught | Other reports |");
            sb.AppendLine("|---|---|---|---|---|---|");
            foreach (var g in rows.GroupBy(r => r.Agent))
                sb.AppendLine($"| {g.Key} | {g.Count()} | {g.Average(r => r.Coverage):0}% ({g.Min(r => r.Coverage):0} to {g.Max(r => r.Coverage):0}%) | " +
                              $"{g.Sum(r => r.Reached)} of {g.Sum(r => r.Total)} | {g.Sum(r => r.Caught)} of {g.Sum(r => r.Reached)} | {g.Sum(r => r.Other)} |");

            sb.AppendLine();
            sb.AppendLine("## Detectors");
            sb.AppendLine("| Planted bug | Reached | Caught |");
            sb.AppendLine("|---|---|---|");
            var types = rows.SelectMany(r => r.Types.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)).Select(t => t.Split('='));
            foreach (var g in types.GroupBy(t => t[0]))
                sb.AppendLine($"| {g.Key} | {g.Count()} | {g.Count(t => t[1] == "caught")} |");

            sb.AppendLine();
            sb.AppendLine("## Every run");
            sb.AppendLine("| Agent | Seed | Time | Covered | Reached | Caught | Other reports | Ended because |");
            sb.AppendLine("|---|---|---|---|---|---|---|---|");
            foreach (var r in rows)
                sb.AppendLine($"| {r.Agent} | {r.Seed} | {r.Seconds}s | {r.Coverage:0}% | {r.Reached} of {r.Total} | {r.Caught} of {r.Reached} | {r.Other} | {r.Reason} |");

            string dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "QAReports");
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, "BENCHMARK_" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss") + ".md");
            File.WriteAllText(file, sb.ToString());
            Debug.Log($"[QAHarness] BENCHMARK {state}: {file}");
            EditorUtility.RevealInFinder(file);
        }
    }
}
