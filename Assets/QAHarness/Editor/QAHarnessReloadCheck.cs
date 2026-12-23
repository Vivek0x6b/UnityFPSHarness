using UnityEditor;
using UnityEngine;

namespace QAHarness.EditorTools
{
    // Developers often change a script while the game is running, and Unity then reloads all scripts.
    // This check does the same, stops the game, and then plays the level to see if it can still be finished.
    [InitializeOnLoad]
    public static class QAHarnessReloadCheck
    {
        const string PhaseKey = "QAHarness.ReloadPhase";   // 0 off, 1 waiting to reload, 2 reloaded, 3 stopping
        const double Wait = 3;

        static double nextTime;

        static QAHarnessReloadCheck()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            if (SessionState.GetInt(PhaseKey, 0) == 0) return;

            // This runs again after every script reload, so phase 1 in Play mode means the reload just happened.
            if (EditorApplication.isPlaying && SessionState.GetBool("QAHarness.ReloadAsked", false))
            {
                SessionState.SetBool("QAHarness.ReloadAsked", false);
                SessionState.SetInt(PhaseKey, 2);
                Debug.Log("[QAHarness] Scripts were reloaded while the game was running. Stopping and playing again.");
            }
            nextTime = EditorApplication.timeSinceStartup + Wait;
            EditorApplication.update += Update;
        }

        [MenuItem("QA Harness/Run Script Reload Check (can the level still be finished?, 4 min)", priority = 0)]
        public static void Begin()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[QAHarness] Stop Play mode first."); return; }
            SessionState.SetInt(PhaseKey, 1);
            SessionState.SetBool("QAHarness.ReloadAsked", false);
            nextTime = double.MaxValue;
            EditorApplication.update -= Update;
            EditorApplication.update += Update;
            EditorApplication.isPlaying = true;
        }

        static void Update()
        {
            int phase = SessionState.GetInt(PhaseKey, 0);
            if (phase == 0) { EditorApplication.update -= Update; return; }
            if (!EditorApplication.isPlaying || EditorApplication.timeSinceStartup < nextTime) return;
            nextTime = double.MaxValue;

            if (phase == 1)
            {
                SessionState.SetBool("QAHarness.ReloadAsked", true);
                EditorUtility.RequestScriptReload();
            }
            else if (phase == 2)
            {
                SessionState.SetInt(PhaseKey, 3);
                EditorApplication.isPlaying = false;
            }
        }

        static void OnPlayModeChanged(PlayModeStateChange change)
        {
            int phase = SessionState.GetInt(PhaseKey, 0);
            if (phase == 0) return;
            if (change == PlayModeStateChange.EnteredPlayMode && phase == 1)
                nextTime = EditorApplication.timeSinceStartup + Wait;
            if (change != PlayModeStateChange.EnteredEditMode) return;

            SessionState.SetInt(PhaseKey, 0);
            EditorApplication.update -= Update;
            if (phase == 3) EditorApplication.delayCall += () => QAHarnessMenu.Run(1234, AgentKind.Hunter, 180f);
            else Debug.LogWarning("[QAHarness] The script reload check was stopped before the reload.");
        }
    }
}
