using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

namespace QAHarness
{
    // Goes through a fixed list of movement tests: jump against every crate, low wall and similar object,
    // jump under ceilings, and crouch quickly. It stops when the list is done.
    public class MovementAgent : IAgent
    {
        const int MaxObjects = 24;
        const int MaxCeilings = 4;
        const int MaxCrouches = 3;
        const float TravelTimeout = 20f;

        enum Test { JumpAgainst, JumpUnderCeiling, CrouchQuickly }
        enum Phase { Choosing, Travelling, Turning, Testing, Landing }

        class Job { public Test Test; public string Name; public Vector3 Stand; public Vector3 Face; }

        readonly List<Job> jobs = new List<Job>();
        readonly HunterAgent body = new HunterAgent();
        Job job;
        Phase phase;
        float phaseStart;
        float nextPathTime;
        bool hasStep;
        Vector3 step;
        float longestHang;
        int reportsAtStart;

        public readonly List<string> Log = new List<string>();
        public readonly List<TestEntry> Results = new List<TestEntry>();
        public string Name => "MovementAgent";
        public bool Done { get; private set; }

        public MovementAgent(IGameAdapter adapter, CoverageMap map)
        {
            Vector3 start = adapter.Player.position;
            AddObjects(adapter, start);

            // One spot per ceiling area, spread over the level.
            var chosen = new List<Vector3>();
            foreach (var s in map.Spots)
            {
                if (chosen.Count >= MaxCeilings) break;
                if (!WorldSensor.HasLowCeiling(s.Position) || chosen.Any(c => Vector3.Distance(c, s.Position) < 12f)) continue;
                chosen.Add(s.Position);
                jobs.Add(new Job { Test = Test.JumpUnderCeiling, Name = s.Id, Stand = s.Position, Face = s.Position });
            }

            foreach (var s in map.Spots.OrderBy(s => Vector3.Distance(s.Position, start)).Take(MaxCrouches))
                jobs.Add(new Job { Test = Test.CrouchQuickly, Name = s.Id, Stand = s.Position, Face = s.Position });

            Debug.Log($"[QAHarness] Movement check: {jobs.Count} tests planned.");
        }

        void AddObjects(IGameAdapter adapter, Vector3 start)
        {
            var centers = new List<Vector3>();
            foreach (var c in Object.FindObjectsByType<Collider>(FindObjectsSortMode.None)
                         .Where(c => c.enabled && !c.isTrigger)
                         .OrderByDescending(c => c.bounds.size.y))
            {
                if (centers.Count >= MaxObjects) return;
                Vector3 size = c.bounds.size;
                bool rightSize = size.y > 0.8f && size.y < 4f && Mathf.Max(size.x, size.z) < 7f && Mathf.Max(size.x, size.z) > 0.4f;
                if (!rightSize || c.transform.IsChildOf(adapter.Player)) continue;
                if (c.GetComponentInParent<NavMeshAgent>() != null || c.GetComponentInParent<CharacterController>() != null
                    || c.GetComponentInParent<Rigidbody>() != null) continue;
                Vector3 center = c.bounds.center;
                if (centers.Any(p => Vector3.Distance(p, center) < 1f)) continue;

                // Find a side of it that the player can walk to.
                float floor = c.bounds.min.y;
                Vector3 e = c.bounds.extents;
                foreach (var side in new[] { new Vector3(e.x + 0.8f, 0, 0), new Vector3(-e.x - 0.8f, 0, 0), new Vector3(0, 0, e.z + 0.8f), new Vector3(0, 0, -e.z - 0.8f) })
                {
                    var point = new Vector3(center.x, floor, center.z) + side;
                    if (!WorldSensor.TryReach(start, point, 0.6f, out Vector3 stand)) continue;
                    centers.Add(center);
                    jobs.Add(new Job { Test = Test.JumpAgainst, Name = c.name, Stand = stand, Face = center });
                    break;
                }
            }
        }

        public void Reset(int seed) => body.Reset(seed);

        void Enter(Phase next, Observation obs)
        {
            phase = next;
            phaseStart = obs.Time;
        }

        public AgentAction Decide(Observation obs, float deltaTime)
        {
            float t = obs.Time - phaseStart;
            switch (phase)
            {
                case Phase.Choosing:
                    if (jobs.Count == 0) { Done = true; return default; }
                    job = jobs.OrderBy(j => Vector3.Distance(j.Stand, obs.Position)).First();
                    jobs.Remove(job);
                    nextPathTime = 0f;
                    longestHang = 0f;
                    Enter(Phase.Travelling, obs);
                    return default;

                case Phase.Travelling:
                    Vector3 flat = job.Stand - obs.Position;
                    float height = Mathf.Abs(flat.y);
                    flat.y = 0f;
                    if (flat.magnitude < 0.9f && height < 2.5f)
                    {
                        Enter(Phase.Turning, obs);
                        return default;
                    }
                    if (t > TravelTimeout)
                    {
                        Finish("could not reach it", obs);
                        return default;
                    }
                    return Walk(obs, deltaTime);

                case Phase.Turning:
                    if (t > 0.7f)
                    {
                        longestHang = 0f;
                        reportsAtStart = obs.ReportCount;
                        Enter(Phase.Testing, obs);
                    }
                    return new AgentAction { Look = FaceJob(obs, deltaTime) };

                case Phase.Testing:
                    longestHang = Mathf.Max(longestHang, obs.HangSeconds);
                    if (t > 3f)
                    {
                        Enter(Phase.Landing, obs);
                        return default;
                    }
                    return DoTest(obs, t, deltaTime);

                default:
                    longestHang = Mathf.Max(longestHang, obs.HangSeconds);
                    if (t > 1.2f) Finish(longestHang >= 0.25f ? $"hung in the air for {longestHang:0.0} s" : "normal", obs);
                    return default;
            }
        }

        Vector2 FaceJob(Observation obs, float deltaTime)
        {
            float yaw = job.Test == Test.JumpAgainst ? AgentMath.YawTo(obs.Position, job.Face) : obs.Yaw;
            return AgentMath.LookToward(obs, yaw, 0f, deltaTime);
        }

        AgentAction DoTest(Observation obs, float t, float deltaTime)
        {
            var action = new AgentAction { Look = FaceJob(obs, deltaTime) };
            switch (job.Test)
            {
                case Test.JumpAgainst:
                    action.Move = new Vector2(0f, 1f);
                    action.Jump = Mathf.Repeat(t, 0.15f) < 0.07f;   // press quickly, like an impatient player
                    break;
                case Test.JumpUnderCeiling:
                    action.Jump = Mathf.Repeat(t, 1.5f) < 0.07f;    // single jumps with time to land
                    break;
                default:
                    // 8 quick presses. An even number, so games where crouch is a switch end up standing.
                    action.Crouch = t < 2.4f && Mathf.Repeat(t, 0.3f) < 0.15f;
                    break;
            }
            return action;
        }

        AgentAction Walk(Observation obs, float deltaTime)
        {
            if (obs.Time >= nextPathTime)
            {
                nextPathTime = obs.Time + 0.25f;
                hasStep = WorldSensor.TryGetPathStep(obs.Position, job.Stand, out step);
            }
            obs.HasEnemy = true;
            obs.EnemyVisible = false;
            obs.EnemyPosition = job.Stand;
            obs.HasPathStep = true;
            obs.PathStep = hasStep ? step : job.Stand;
            var action = body.Decide(obs, deltaTime);
            action.Sprint = false;
            return action;
        }

        void Finish(string result, Observation obs)
        {
            int reports = phase == Phase.Landing ? obs.ReportCount - reportsAtStart : 0;
            string test = job.Test == Test.JumpAgainst ? "jump against it" : job.Test == Test.JumpUnderCeiling ? "jump under a ceiling" : "crouch quickly";
            Results.Add(new TestEntry { name = job.Name, test = test, time = obs.Time, hang = longestHang, reached = phase == Phase.Landing, reports = reports });
            Log.Add($"{obs.Time:0}s | {job.Name} | {test} | {result} | {reports}");
            Debug.Log($"[QAHarness] Movement test at {job.Name}, {test}: {result}");
            Enter(Phase.Choosing, obs);
        }
    }
}
