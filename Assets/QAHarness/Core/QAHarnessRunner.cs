using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace QAHarness
{
    // Runs one autonomous test session: agent plays, detectors watch, reports get written.
    public class QAHarnessRunner : MonoBehaviour
    {
        public int Seed = 1234;
        public float SessionSeconds = 120f;
        public bool GodMode = true;
        public bool StopPlayModeWhenDone = true;

        HarnessContext ctx;
        VirtualInputDriver input;
        List<IDetector> detectors;
        ReportWriter writer;
        bool finished;
        float distance;
        Vector3 lastPos;
        float startTime;
        int oldVSync;
        int oldTargetFps;
        float oldCaptureDelta;
        bool timingChanged;

        IEnumerator Start()
        {
            DontDestroyOnLoad(gameObject);

            // Pick the first adapter that recognizes the game in this scene.
            var adapters = GetComponents<MonoBehaviour>().OfType<IGameAdapter>().ToList();
            IGameAdapter adapter = null;
            float deadline = Time.realtimeSinceStartup + 10f;
            while (adapter == null)
            {
                adapter = adapters.FirstOrDefault(a => a.TryBind());
                if (adapter != null) break;
                if (Time.realtimeSinceStartup > deadline)
                {
                    Debug.LogWarning("[QAHarness] No adapter could find a player in this scene. Session cancelled.");
                    yield break;
                }
                yield return null;
            }

            FixTiming();
            adapter.SetGodMode(GodMode);
            yield return new WaitForSeconds(1f); // let the level settle

            ctx = new HarnessContext
            {
                Adapter = adapter,
                Agent = new RandomAgent(),
                Seed = Seed,
                SpawnPosition = adapter.Player.position
            };
            ctx.Agent.Reset(Seed);

            writer = new ReportWriter(adapter.GameName, ctx.Agent.Name, Seed);
            ctx.OnReport = writer.WriteBug;

            detectors = new List<IDetector>
            {
                new ConsoleErrorDetector(),
                new StuckDetector(),
                new FallThroughDetector(),
                new HealthDetector(),
                new FrameHitchDetector()
            };
            foreach (var d in detectors) d.Begin(ctx);

            input = new VirtualInputDriver();
            startTime = Time.time;
            lastPos = adapter.Player.position;
            Debug.Log($"[QAHarness] Session started: {adapter.GameName}, agent {ctx.Agent.Name}, seed {Seed}, {SessionSeconds:0}s, god mode {GodMode}.");

            while (ctx.StopReason == null)
            {
                ctx.SessionTime = Time.time - startTime;

                if (ctx.SessionTime >= SessionSeconds) { ctx.RequestStop("Time limit reached"); break; }
                if (adapter.Player == null) { ctx.RequestStop("Player removed from scene"); break; }
                if (adapter.IsPlayerDead) { ctx.RequestStop("Player died"); break; }
                if (adapter.IsGameOver) { ctx.RequestStop("Game ended"); break; }

                Cursor.lockState = CursorLockMode.Locked; // the game ignores input when the cursor is free

                var p = adapter.Player;
                var obs = new Observation
                {
                    Position = p.position,
                    Forward = p.forward,
                    CameraPitch = GetCameraPitch(),
                    Health = adapter.CurrentHealth,
                    MaxHealth = adapter.MaxHealth,
                    Time = ctx.SessionTime
                };

                var action = ctx.Agent.Decide(obs, Time.deltaTime);
                ctx.CurrentAction = action;
                ctx.RecordAction(action);
                input.Apply(action);

                foreach (var d in detectors) d.Tick(ctx);

                distance += Vector3.Distance(lastPos, p.position);
                lastPos = p.position;
                yield return null;
            }

            Finish();
        }

        // Same time step every frame, so runs with the same seed stay as close as possible.
        void FixTiming()
        {
            oldVSync = QualitySettings.vSyncCount;
            oldTargetFps = Application.targetFrameRate;
            oldCaptureDelta = Time.captureDeltaTime;
            timingChanged = true;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 60;
            Time.captureDeltaTime = 1f / 60f;
            Random.InitState(Seed);
        }

        static float GetCameraPitch()
        {
            var cam = Camera.main;
            if (cam == null) return 0f;
            return Mathf.Asin(Mathf.Clamp(cam.transform.forward.y, -1f, 1f)) * Mathf.Rad2Deg;
        }

        void RestoreTiming()
        {
            if (!timingChanged) return;
            timingChanged = false;
            QualitySettings.vSyncCount = oldVSync;
            Application.targetFrameRate = oldTargetFps;
            Time.captureDeltaTime = oldCaptureDelta;
        }

        void Finish()
        {
            if (finished) return;
            finished = true;
            RestoreTiming();

            if (input != null)
            {
                input.Release();
                input.Dispose();
                input = null;
            }
            if (ctx == null) return;

            foreach (var d in detectors) d.End(ctx);
            writer.WriteSummary(ctx, distance);
            Debug.Log($"[QAHarness] Session finished: {ctx.StopReason}. {ctx.Bugs.Count} issue(s) found. Reports: {writer.SessionDir}");

#if UNITY_EDITOR
            if (StopPlayModeWhenDone) UnityEditor.EditorApplication.isPlaying = false;
#endif
        }

        void OnDestroy()
        {
            if (ctx != null) ctx.RequestStop("Stopped manually");
            Finish();
        }
    }
}
