using System;
using System.Linq;
using UnityEngine;

namespace QAHarness
{
    // Starts a session when requested from the "QA Harness" menu.
    // Finds every game adapter in the project automatically, so new games only need a new adapter file.
    public static class QAHarnessBootstrap
    {
        public const string RunKey = "QAHarness.RunRequested";
        public const string SeedKey = "QAHarness.Seed";
        public const string AgentKey = "QAHarness.Agent";
        public const string PlantKey = "QAHarness.Plant";
        public const string TourKey = "QAHarness.Tour";
        public const string CompletedKey = "QAHarness.Completed";
        public const string BenchRowsKey = "QAHarness.BenchRows";
        public const string DurationKey = "QAHarness.Duration";
        public const string VerdictKey = "QAHarness.Verdict";
        public const string ReportKey = "QAHarness.Report";

        // Unity freezes the game when its window is not in front. This has to be off before the first frame,
        // or a benchmark left alone gets stuck at the start of the next run.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void KeepRunningInBackground()
        {
#if UNITY_EDITOR
            if (UnityEditor.SessionState.GetBool(RunKey, false)) Application.runInBackground = true;
#endif
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoStart()
        {
#if UNITY_EDITOR
            if (!UnityEditor.SessionState.GetBool(RunKey, false)) return;
            UnityEditor.SessionState.SetBool(RunKey, false);
            Launch(UnityEditor.SessionState.GetInt(SeedKey, 1234),
                   UnityEditor.SessionState.GetFloat(DurationKey, 120f),
                   (AgentKind)UnityEditor.SessionState.GetInt(AgentKey, 0),
                   UnityEditor.SessionState.GetBool(PlantKey, false),
                   UnityEditor.SessionState.GetBool(TourKey, false));
#endif
        }

        public static QAHarnessRunner Launch(int seed, float seconds, AgentKind kind = AgentKind.Monkey, bool plantBugs = false, bool tour = false)
        {
            var go = new GameObject("QA Harness");

            var adapterTypes = AppDomain.CurrentDomain.GetAssemblies()
                .SelectMany(SafeTypes)
                .Where(t => !t.IsAbstract
                            && typeof(MonoBehaviour).IsAssignableFrom(t)
                            && typeof(IGameAdapter).IsAssignableFrom(t));
            foreach (var t in adapterTypes) go.AddComponent(t);

            var runner = go.AddComponent<QAHarnessRunner>();
            runner.Seed = seed;
            runner.Kind = kind;
            runner.PlantBugs = plantBugs;
            runner.Tour = tour;
            runner.SessionSeconds = seconds;
            return runner;
        }

        static Type[] SafeTypes(System.Reflection.Assembly a)
        {
            try { return a.GetTypes(); }
            catch { return Type.EmptyTypes; }
        }
    }
}
