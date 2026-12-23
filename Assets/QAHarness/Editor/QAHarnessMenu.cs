using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace QAHarness.EditorTools
{
    // Adds the "QA Harness" menu to the Unity menu bar. Runs on whatever scene is open.
    public static class QAHarnessMenu
    {
        const float DefaultSeconds = 120f;

        [MenuItem("QA Harness/Run AI Session (uses OpenAI credit)", priority = 0)]
        static void RunAi() => Run(1234, AgentKind.AI, 180f);

        [MenuItem("QA Harness/Run Playthrough (Hunter, can the level be finished?, up to 5 min)", priority = 0)]
        static void RunHunter() => Run(1234, AgentKind.Hunter, 300f);

        [MenuItem("QA Harness/Run Monkey Session (seed 1234)", priority = 1)]
        static void RunFixedSeed() => Run(1234);

        [MenuItem("QA Harness/Run Monkey Session (random seed)", priority = 2)]
        static void RunRandomSeed() => Run(new System.Random().Next(1, 100000));

        [MenuItem("QA Harness/Run Movement Check (jump, crouch, up to 5 min)", priority = 0)]
        static void RunMovement() => Run(1234, AgentKind.Movement, 300f);

        [MenuItem("QA Harness/Run Detector Check (all 5 planted bugs, 2 min)", priority = 39)]
        static void RunDetectorCheck() => Run(1234, AgentKind.Monkey, 180f, true, true);

        [MenuItem("QA Harness/Open Reports Folder", priority = 20)]
        static void OpenReports()
        {
            string dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "QAReports");
            Directory.CreateDirectory(dir);
            EditorUtility.RevealInFinder(dir);
        }

        [MenuItem("QA Harness/Mark Last Run's Bugs as Known", priority = 21)]
        static void MarkKnown()
        {
            string project = Directory.GetParent(Application.dataPath).FullName;
            string root = Path.Combine(project, "QAReports");
            string last = Directory.Exists(root)
                ? Directory.GetFiles(root, "result.json", SearchOption.AllDirectories).OrderByDescending(File.GetLastWriteTime).FirstOrDefault()
                : null;
            if (last == null) { Debug.LogWarning("[QAHarness] No finished run found."); return; }
            int added = new KnownIssues(project).Add(JsonUtility.FromJson<ReportData>(File.ReadAllText(last)).bugs);
            Debug.Log($"[QAHarness] {added} bug(s) added to QAKnownIssues.txt.");
        }

        public static void Run(int seed, AgentKind kind = AgentKind.Monkey, float seconds = DefaultSeconds, bool plantBugs = false, bool tour = false)
        {
            if (EditorApplication.isPlaying)
            {
                Debug.LogWarning("[QAHarness] Stop Play mode first, then run the session.");
                return;
            }
            // Load changed scripts first, so a run never uses an old version of the harness.
            AssetDatabase.Refresh();
            if (EditorApplication.isCompiling)
            {
                Debug.LogWarning("[QAHarness] Unity is loading changed scripts. Wait until it is done and start the run again.");
                return;
            }
            SessionState.SetBool(QAHarnessBootstrap.RunKey, true);
            SessionState.SetInt(QAHarnessBootstrap.AgentKey, (int)kind);
            SessionState.SetBool(QAHarnessBootstrap.PlantKey, plantBugs);
            SessionState.SetBool(QAHarnessBootstrap.TourKey, tour);
            SessionState.SetInt(QAHarnessBootstrap.SeedKey, seed);
            SessionState.SetFloat(QAHarnessBootstrap.DurationKey, seconds);
            EditorApplication.ExecuteMenuItem("Window/General/Game"); // focus the Game view so it receives input
            EditorApplication.isPlaying = true;
        }
    }
}
