using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace QAHarness
{
    public enum AgentKind { Monkey, Hunter, AI, Rules, Movement }

    // Runs one autonomous test session: agent plays, detectors watch, reports get written.
    public class QAHarnessRunner : MonoBehaviour
    {
        public int Seed = 1234;
        public AgentKind Kind = AgentKind.Monkey;
        public bool PlantBugs = false;
        public bool Tour = false;
        public float SessionSeconds = 120f;
        public bool GodMode = true;
        public bool StopPlayModeWhenDone = true;

        HarnessContext ctx;
        VirtualInputDriver input;
        List<IDetector> detectors;
        MovementDetector movement;
        CharacterController body;
        float testSeconds;
        ReportWriter writer;
        bool finished;
        float distance;
        Vector3 lastPos;
        float startTime;
        int oldVSync;
        int oldTargetFps;
        float oldCaptureDelta;
        bool timingChanged;
        string status = "Starting";
        float nextStatusLog = 10f;
        bool sawForwardKey;
        float yawPerPixel;
        float pitchPerPixel;
        float nextPathTime;
        bool hasPathStep;
        Vector3 pathStep;

        IEnumerator Start()
        {
            DontDestroyOnLoad(gameObject);

            // Pick the first adapter that recognizes the game in this scene.
            var adapters = GetComponents<MonoBehaviour>().OfType<IGameAdapter>().ToList();
            IGameAdapter adapter = null;
            float deadline = Time.realtimeSinceStartup + 30f;
            while (adapter == null)
            {
                adapter = adapters.FirstOrDefault(a => a.TryBind());
                if (adapter != null) break;
                if (Time.realtimeSinceStartup > deadline)
                {
                    Debug.LogWarning("[QAHarness] No adapter could start in this scene. Open a level with a player first. Session cancelled.");
#if UNITY_EDITOR
                    if (StopPlayModeWhenDone) UnityEditor.EditorApplication.isPlaying = false;
#endif
                    yield break;
                }
                yield return null;
            }

            FixTiming();
            adapter.SetGodMode(GodMode);
            yield return new WaitForSeconds(1f); // let the level settle

            input = new VirtualInputDriver(adapter.SprintIsToggle, adapter.CrouchKey);
            bool inputWorks = false;
            yield return InputSelfTest(adapter, ok => inputWorks = ok);
            if (!inputWorks)
            {
                Finish();
                yield break;
            }

            if (Kind == AgentKind.AI && !OpenAiClient.HasKey)
            {
                Debug.LogError("[QAHarness] OPENAI_API_KEY not found. Set it, then restart Unity and Unity Hub.");
                Finish();
                yield break;
            }

            var coverage = new CoverageMap(adapter.Player.position);
            Debug.Log($"[QAHarness] Coverage map: {coverage.Spots.Count} reachable spots.");

            ctx = new HarnessContext
            {
                Adapter = adapter,
                Agent = CreateAgent(adapter, coverage),
                Coverage = coverage,
                Seed = Seed,
                SpawnPosition = adapter.Player.position
            };
            ctx.Agent.Reset(Seed);
            if (PlantBugs) ctx.Planted = new PlantedBugs(adapter, coverage, ctx.SpawnPosition, Seed, Tour);

            writer = new ReportWriter(adapter.GameName, ctx.Agent.Name, Seed);
            ctx.OnReport = writer.WriteBug;

            body = adapter.Player.GetComponentInChildren<CharacterController>();
            StartDetectors();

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

                if (ctx.Agent is MovementAgent tests && tests.Done) { ctx.RequestStop("All movement tests done"); break; }

                if (ctx.Agent is AiAgent ai && ai.FatalError != null)
                {
                    Debug.LogError($"[QAHarness] AI session stopped: {ai.FatalError}.");
                    ctx.RequestStop(ai.FatalError);
                    break;
                }

                Cursor.lockState = CursorLockMode.Locked; // the game ignores input when the cursor is free

                var p = adapter.Player;
                var obs = new Observation
                {
                    Position = p.position,
                    Forward = p.forward,
                    CameraPitch = GetCameraPitch(),
                    Health = adapter.CurrentHealth,
                    MaxHealth = adapter.MaxHealth,
                    Time = ctx.SessionTime,
                    ReportCount = ctx.Bugs.Count,
                    HangSeconds = movement.HangSeconds,
                    YawPerPixel = yawPerPixel,
                    PitchPerPixel = pitchPerPixel
                };
                obs.EyePosition = Camera.main != null ? Camera.main.transform.position : p.position + Vector3.up * 1.6f;
                obs.HasEnemy = adapter.TryGetEnemy(obs.EyePosition, out obs.EnemyPosition, out obs.EnemyVisible);
                if (Kind != AgentKind.Monkey && obs.HasEnemy && ctx.SessionTime >= nextPathTime)
                {
                    nextPathTime = ctx.SessionTime + 0.25f;
                    hasPathStep = WorldSensor.TryGetPathStep(p.position, obs.EnemyPosition, out pathStep);
                }
                obs.HasPathStep = hasPathStep;
                obs.PathStep = pathStep;

                var action = ctx.Agent.Decide(obs, Time.deltaTime);
                if (adapter.NeedsReload)
                {
                    action.Fire = false;
                    action.Reload = Mathf.Repeat(ctx.SessionTime, 0.5f) < 0.1f;
                }
                ctx.CurrentAction = action;
                ctx.RecordAction(action);
                input.Apply(action);
                ctx.RecordFrame(new ReplayFrame { Feet = Feet(p.position), Yaw = obs.Yaw, Pitch = obs.CameraPitch, OnFloor = movement.OnFloor, Action = action });

                ctx.Planted?.Tick(ctx);
                foreach (var d in detectors) d.Tick(ctx);

                distance += Vector3.Distance(lastPos, p.position);
                lastPos = p.position;
                coverage.MarkVisited(p.position);

                status = $"{ctx.SessionTime:0}s / {SessionSeconds:0}s   covered {coverage.Percent:0}%   issues {ctx.Bugs.Count}\n{action}";
                if (ctx.SessionTime >= nextStatusLog)
                {
                    nextStatusLog += 10f;
                    Debug.Log($"[QAHarness] {ctx.SessionTime:0}s: walked {distance:0} m, covered {coverage.Percent:0}%, position {p.position}, pitch {obs.CameraPitch:0}, {action}");
                }
                yield return null;
            }

            testSeconds = ctx.SessionTime;
            if (Kind == AgentKind.Hunter && ctx.StopReason == "Time limit reached" && ctx.Bugs.All(b => b.Severity != "Critical"))
                ctx.Report(new BugReport
                {
                    Title = "The bot could not finish the level in time",
                    Severity = "Needs review",
                    Category = "Game progress",
                    Detector = "Playthrough",
                    Expected = $"The level can be finished in {SessionSeconds:0} seconds.",
                    Actual = $"{adapter.GetEnemies().Count()} enemies were left. The bot may have played badly, so a person should check."
                });
            bool stillPlaying = adapter.Player != null && !adapter.IsPlayerDead && !adapter.IsGameOver;
            if (ctx.Planted == null && stillPlaying) yield return RepeatBugs(adapter);
            Finish();
        }

        void StartDetectors()
        {
            movement = new MovementDetector();
            detectors = new List<IDetector>
            {
                new ConsoleErrorDetector(),
                new StuckDetector(),
                new FallThroughDetector(),
                new HealthDetector(),
                new FrameHitchDetector(),
                new NavMeshDetector(),
                new ProgressDetector(),
                movement
            };
            foreach (var d in detectors) d.Begin(ctx);
        }

        Vector3 Feet(Vector3 position) => body != null ? new Vector3(position.x, body.bounds.min.y, position.z) : position;

        // These describe a state of the level that stays the same, or need something special first, like a kill.
        static readonly string[] NotRepeated = { "ProgressDetector", "NavMeshDetector", "Playthrough", "ConsoleErrorDetector" };

        // Small differences add up while walking, so a jump bug is repeated from the last time the player
        // stood on the floor, at least a second before it. Other bugs need the whole recording.
        static int ReplayStart(BugReport bug)
        {
            if (bug.Detector != "MovementDetector") return 0;
            for (int i = Mathf.Min(bug.ReplayBugFrame - 60, bug.Replay.Count - 1); i > 0; i--)
                if (bug.Replay[i].OnFloor) return i;
            return 0;
        }

        // Goes back to where each bug started and presses the same keys again, to see if it happens every time.
        IEnumerator RepeatBugs(IGameAdapter adapter)
        {
            const int tries = 3, maxBugs = 10;
            foreach (var bug in ctx.Bugs.Where(b => b.Replay.Count > 0 && !NotRepeated.Contains(b.Detector)).Take(maxBugs).ToList())
            {
                int start = ReplayStart(bug);
                var first = bug.Replay[start];
                for (int i = 0; i < tries; i++)
                {
                    foreach (var d in detectors) d.End(ctx);
                    ctx.RepeatReports = new List<BugReport>();
                    status = $"Repeating {bug.Id}, try {i + 1} of {tries}";

                    adapter.Teleport(first.Feet);
                    input.Release();
                    for (float t = 0f; t < 1.2f; t += Time.deltaTime)   // land, then look the same way as before
                    {
                        if (adapter.Player == null || adapter.IsPlayerDead) yield break;
                        Cursor.lockState = CursorLockMode.Locked;
                        var p = adapter.Player;
                        var obs = new Observation { Forward = p.forward, CameraPitch = GetCameraPitch(), YawPerPixel = yawPerPixel, PitchPerPixel = pitchPerPixel };
                        input.Apply(new AgentAction { Look = AgentMath.LookToward(obs, first.Yaw, first.Pitch, Time.deltaTime) });
                        yield return null;
                    }

                    StartDetectors();
                    int after = 60;
                    for (int f = start; f < bug.Replay.Count + after; f++)
                    {
                        if (adapter.Player == null || adapter.IsPlayerDead) yield break;
                        Cursor.lockState = CursorLockMode.Locked;
                        ctx.SessionTime = Time.time - startTime;
                        ctx.CurrentAction = f < bug.Replay.Count ? bug.Replay[f].Action : default;
                        input.Apply(ctx.CurrentAction);
                        foreach (var d in detectors) d.Tick(ctx);
                        yield return null;
                    }

                    bug.Tries++;
                    if (ctx.RepeatReports.Any(r => r.Detector == bug.Detector && KnownIssues.Plain(r.Title) == KnownIssues.Plain(bug.Title)))
                        bug.Reproduced++;
                }
                Debug.Log($"[QAHarness] {bug.Id} repeated: {bug.Reproduced} of {bug.Tries} times.");
            }
        }

        IAgent CreateAgent(IGameAdapter adapter, CoverageMap coverage)
        {
            switch (Kind)
            {
                case AgentKind.AI: return new AiAgent(adapter, coverage, true, SessionSeconds);
                case AgentKind.Rules: return new AiAgent(adapter, coverage, false, SessionSeconds);
                case AgentKind.Hunter: return new HunterAgent();
                case AgentKind.Movement: return new MovementAgent(adapter, coverage);
                default: return new RandomAgent();
            }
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

        // Presses walk, turn and jump, and checks that the player really reacts.
        // Without this, a broken setup would look like a clean run with no bugs.
        IEnumerator InputSelfTest(IGameAdapter adapter, System.Action<bool> done)
        {
            status = "Input self-test";
            var p = adapter.Player;

            sawForwardKey = false;
            float walked = 0f;
            var directions = new[] { new Vector2(0, 1), new Vector2(0, -1), new Vector2(1, 0), new Vector2(-1, 0) };
            foreach (var dir in directions)
            {
                Vector3 from = p.position;
                yield return Hold(new AgentAction { Move = dir }, 0.5f);
                Vector3 delta = p.position - from;
                delta.y = 0f;
                walked = Mathf.Max(walked, delta.magnitude);
            }

            // Turn a little and measure it, so agents can aim at any mouse sensitivity.
            const int lookFrames = 15;
            const float lookPixels = 2f;
            float yaw = p.eulerAngles.y;
            yield return HoldFrames(new AgentAction { Look = new Vector2(lookPixels, 0f) }, lookFrames);
            float turnedBy = Mathf.DeltaAngle(yaw, p.eulerAngles.y);
            yawPerPixel = turnedBy / (lookFrames * lookPixels);

            // Try both ways, because the camera may already be at its up or down limit.
            float pitch = GetCameraPitch();
            yield return HoldFrames(new AgentAction { Look = new Vector2(0f, lookPixels) }, lookFrames);
            float up = GetCameraPitch() - pitch;
            pitch = GetCameraPitch();
            yield return HoldFrames(new AgentAction { Look = new Vector2(0f, -lookPixels) }, lookFrames);
            float down = GetCameraPitch() - pitch;
            float pitchChange = Mathf.Abs(up) > Mathf.Abs(down) ? up : -down;
            pitchPerPixel = pitchChange / (lookFrames * lookPixels);

            float groundY = p.position.y;
            float peak = 0f;
            input.Apply(new AgentAction { Jump = true });
            yield return null;
            for (float t = 0f; t < 0.6f; t += Time.deltaTime)
            {
                input.Apply(new AgentAction());
                peak = Mathf.Max(peak, p.position.y - groundY);
                yield return null;
            }

            bool ok = walked > 0.3f && Mathf.Abs(turnedBy) > 0.5f;
            string result = $"walk {walked:0.00} m, turn {turnedBy:0.0} deg, look {pitchChange:0.0} deg, jump {peak:0.00} m, " +
                            $"key received {sawForwardKey}, cursor {Cursor.lockState}, focused {Application.isFocused}, " +
                            $"time scale {Time.timeScale}";
            if (ok) Debug.Log($"[QAHarness] SELF-TEST PASSED: {result}");
            else Debug.LogError($"[QAHarness] SELF-TEST FAILED, session cancelled: {result}");
            done(ok);
        }

        IEnumerator Hold(AgentAction action, float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                Cursor.lockState = CursorLockMode.Locked;
                input.Apply(action);
                yield return null;
                if (input.ForwardKeyIsDown) sawForwardKey = true;
            }
            input.Release();
            yield return null;
        }

        IEnumerator HoldFrames(AgentAction action, int frames)
        {
            for (int i = 0; i < frames; i++)
            {
                Cursor.lockState = CursorLockMode.Locked;
                input.Apply(action);
                yield return null;
            }
            input.Release();
            yield return null;
            yield return null;
        }

        void OnGUI()
        {
            if (finished) return;
            GUI.Box(new Rect(10, Screen.height - 70, 620, 60), "QA Harness " + "(" + Kind + "): " + status);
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

        static string Number(float f) => f.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);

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
            if (ctx == null)
            {
#if UNITY_EDITOR
                if (StopPlayModeWhenDone) UnityEditor.EditorApplication.isPlaying = false;
#endif
                return;
            }

            foreach (var d in detectors) d.End(ctx);
            (ctx.Agent as System.IDisposable)?.Dispose();
            ctx.Planted?.Score(ctx);
            ctx.Planted?.Dispose();
            ctx.RepeatReports = null;
            if (testSeconds > 0f) ctx.SessionTime = testSeconds;
            string verdict = writer.WriteSummary(ctx, distance);
            if (Tour) Debug.Log($"[QAHarness] DETECTOR CHECK: {ctx.Planted.Caught} of {ctx.Planted.Total} planted bugs caught. {ctx.Planted.TypeResults}");
            Debug.Log($"[QAHarness] Session finished: {ctx.StopReason}. Covered {ctx.Coverage.Percent:0}% of the level. {ctx.Bugs.Count} issue(s) found. Reports: {writer.SessionDir}");

#if UNITY_EDITOR
            UnityEditor.SessionState.SetString(QAHarnessBootstrap.VerdictKey, verdict);
            UnityEditor.SessionState.SetString(QAHarnessBootstrap.ReportKey, writer.PagePath);
            if (ctx.StopReason != "Stopped manually")
                UnityEditor.SessionState.SetBool(QAHarnessBootstrap.CompletedKey, true);
            if (ctx.Planted != null)
                UnityEditor.SessionState.SetString(QAHarnessBootstrap.BenchRowsKey,
                    UnityEditor.SessionState.GetString(QAHarnessBootstrap.BenchRowsKey, "") +
                    string.Join(";", ctx.Agent.Name, Seed, (int)ctx.SessionTime, Number(ctx.Coverage.Percent), ctx.Planted.Reached,
                        ctx.Planted.Caught, ctx.Planted.Total, ctx.Planted.OtherReports, ctx.StopReason, ctx.Planted.TypeResults) + "\n");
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
