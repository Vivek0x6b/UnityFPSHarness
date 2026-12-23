using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace QAHarness.EditorTools
{
    // What happens after a run: open the report page, or give the result back to the command line.
    //
    // From a build script:
    //   Unity.exe -projectPath <folder> -executeMethod QAHarness.EditorTools.QAHarnessFinish.RunFromCommandLine
    //             -qaScene Assets/Scenes/MainArena.unity -qaAgent Movement -qaSeconds 300 -qaSeed 1234
    // Exit code 0 = PASS, 1 = FAIL, 2 = CHECK, 3 = the run did not finish.
    [InitializeOnLoad]
    public static class QAHarnessFinish
    {
        const string CommandLineKey = "QAHarness.CommandLine";

        static QAHarnessFinish()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        static string Argument(string name, string fallback)
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;
        }

        public static void RunFromCommandLine()
        {
            string scene = Argument("-qaScene", null);
            if (!Enum.TryParse(Argument("-qaAgent", "Movement"), true, out AgentKind kind) || scene == null)
            {
                Debug.LogError("[QAHarness] Give a scene with -qaScene and an agent with -qaAgent: "
                               + string.Join(", ", Enum.GetNames(typeof(AgentKind))));
                EditorApplication.Exit(3);
                return;
            }
            EditorSceneManager.OpenScene(scene);
            SessionState.SetBool(CommandLineKey, true);
            SessionState.SetString(QAHarnessBootstrap.VerdictKey, "");
            int.TryParse(Argument("-qaSeed", "1234"), out int seed);
            int.TryParse(Argument("-qaSeconds", "300"), out int seconds);
            QAHarnessMenu.Run(seed, kind, seconds);
        }

        static void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (change != PlayModeStateChange.EnteredEditMode) return;
            string verdict = SessionState.GetString(QAHarnessBootstrap.VerdictKey, "");
            string page = SessionState.GetString(QAHarnessBootstrap.ReportKey, "");
            SessionState.SetString(QAHarnessBootstrap.VerdictKey, "");

            if (SessionState.GetBool(CommandLineKey, false))
            {
                int code = Array.IndexOf(new[] { "PASS", "FAIL", "CHECK" }, verdict);
                Debug.Log($"[QAHarness] Result: {(code < 0 ? "not finished" : verdict)}. Report: {page}");
                EditorApplication.Exit(code < 0 ? 3 : code);
                return;
            }
            if (QAHarnessCodeReview.Running) { QAHarnessCodeReview.SessionEnded(verdict, page); return; }

            // A benchmark has many runs, so it only shows its own table at the end.
            if (verdict != "" && !QAHarnessBenchmark.Running) Application.OpenURL("file:///" + page.Replace('\\', '/').Replace(" ", "%20"));
        }
    }
}
