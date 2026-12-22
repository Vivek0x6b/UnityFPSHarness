using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

namespace QAHarness
{
    // The AI decides WHAT to test and why. The Hunter's movement code carries it out.
    // The AI can only pick from places and actions the harness offers, so it can't invent a location.
    public class AiAgent : IAgent, IDisposable
    {
        const int MaxRequests = 30;
        const int MaxErrorsInARow = 3;
        const float TravelTimeout = 20f;
        const float ActionSeconds = 4f;
        const float AttackAllowedAfter = 120f;   // killing every enemy ends the game, so test first

        static readonly string[] Actions = { "look_around", "jump_repeatedly", "push_into_wall", "shoot_around", "attack_enemy" };

        const string SystemPrompt =
            "You are a game QA tester controlling a player in a first-person shooter. Your goal is to find bugs and cover the whole level, not to win. " +
            "Each turn, choose ONE target id from the list and ONE action to do when you arrive. " +
            "Prefer unvisited places, vary your actions, and try things a normal player would not do. " +
            "Actions: look_around, jump_repeatedly, push_into_wall (check for gaps and stuck spots), shoot_around, " +
            "attack_enemy (only when listed as allowed, and only for a target of type enemy). " +
            "Reply with only a JSON object: {\"target\":\"S1\",\"action\":\"look_around\",\"reason\":\"one short sentence\"}";

        [Serializable] class Decision { public string target; public string action; public string reason; }
        class Target { public string Id; public string Type; public Vector3 Position; public CoverageMap.Spot Spot; }

        enum Phase { Thinking, Travelling, Acting }

        readonly IGameAdapter adapter;
        readonly CoverageMap map;
        readonly OpenAiClient client = new OpenAiClient();
        readonly HunterAgent body = new HunterAgent();
        readonly List<Target> offered = new List<Target>();
        readonly List<string> history = new List<string>();

        System.Random rng;
        Phase phase;
        float phaseStart;
        Target target;
        string action;
        bool aiDisabled;
        int errorsInARow;
        float nextPathTime;
        bool hasStep;
        Vector3 step;
        float actionYaw;

        public readonly List<string> Log = new List<string>();
        public int AiDecisions { get; private set; }
        public string LastError { get; private set; }
        public string FatalError { get; private set; }   // the AI can't work at all, so stop the session
        public int FallbackDecisions { get; private set; }
        public string Usage => $"{client.Requests} requests, {client.InputTokens} input and {client.OutputTokens} output tokens";

        public string Name => $"AiAgent ({client.Model})";

        public AiAgent(IGameAdapter adapter, CoverageMap map)
        {
            this.adapter = adapter;
            this.map = map;
        }

        public void Reset(int seed)
        {
            rng = new System.Random(seed);
            body.Reset(seed);
            phase = Phase.Thinking;
            phaseStart = 0f;
        }

        public void Dispose() => client.Dispose();

        void Enter(Phase next, Observation obs)
        {
            phase = next;
            phaseStart = obs.Time;
        }

        public AgentAction Decide(Observation obs, float deltaTime)
        {
            switch (phase)
            {
                case Phase.Travelling: return Travel(obs, deltaTime);
                case Phase.Acting: return Act(obs, deltaTime);
                default: return Think(obs, deltaTime);
            }
        }

        // ---------- Thinking ----------

        AgentAction Think(Observation obs, float deltaTime)
        {
            var idle = new AgentAction { Look = AgentMath.LookToward(obs, obs.Yaw + 20f, 0f, deltaTime) };

            if (client.Busy)
            {
                if (!client.TryFinish(out string content, out string error)) return idle;
                if (error == null && TryUse(content, obs, out error))
                {
                    errorsInARow = 0;
                    return idle;
                }

                errorsInARow++;
                LastError = error;
                Debug.LogWarning($"[QAHarness] AI request problem: {error}");
                if (error.Contains("insufficient_quota") || error.Contains("credit_balance"))
                    FatalError = "OpenAI account has no API credit";
                else if (error.StartsWith("HTTP 401"))
                    FatalError = "OpenAI rejected the API key";
                if (FatalError != null) return idle;
                if (errorsInARow >= MaxErrorsInARow)
                {
                    aiDisabled = true;
                    Debug.LogWarning("[QAHarness] AI turned off for this session. Continuing with simple rules.");
                }
                Fallback(obs);
                return idle;
            }

            BuildTargets(obs);
            if (offered.Count == 0) return body.Decide(obs, deltaTime);

            if (aiDisabled || client.Requests >= MaxRequests) Fallback(obs);
            else client.Send(SystemPrompt, Describe(obs));
            return idle;
        }

        void BuildTargets(Observation obs)
        {
            offered.Clear();
            foreach (var mark in adapter.GetLandmarks())
                offered.Add(new Target { Id = mark.Name, Type = mark.Type, Position = mark.Position });

            var open = map.Spots.Where(s => !s.Visited && !s.GaveUp)
                .OrderBy(s => Vector3.Distance(s.Position, obs.Position)).ToList();
            var picks = open.Take(6).Concat(open.Skip(6).Reverse().Take(4));
            foreach (var s in picks)
                offered.Add(new Target { Id = s.Id, Type = "unvisited place", Position = s.Position, Spot = s });
        }

        string Describe(Observation obs)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"Time: {obs.Time:0}s. Health: {obs.Health:0}/{obs.MaxHealth:0}. Level covered: {map.Percent:0}%.");
            sb.AppendLine($"attack_enemy allowed: {(obs.Time >= AttackAllowedAfter ? "yes" : "no")}");
            sb.AppendLine("Targets:");
            foreach (var t in offered)
            {
                Vector3 d = t.Position - obs.Position;
                float angle = Mathf.DeltaAngle(obs.Yaw, AgentMath.YawTo(obs.Position, t.Position));
                string side = Mathf.Abs(angle) < 45f ? "ahead" : Mathf.Abs(angle) > 135f ? "behind" : angle > 0f ? "right" : "left";
                sb.AppendLine($"- {t.Id}: {t.Type}, {d.magnitude:0}m {side}, height difference {d.y:0.0}m");
            }
            sb.AppendLine("Your recent tests:");
            if (history.Count == 0) sb.AppendLine("- none yet");
            foreach (var h in history.Skip(Mathf.Max(0, history.Count - 6))) sb.AppendLine("- " + h);
            return sb.ToString();
        }

        bool TryUse(string content, Observation obs, out string error)
        {
            error = null;
            Decision d;
            try { d = JsonUtility.FromJson<Decision>(content); }
            catch { error = "Reply was not valid JSON"; return false; }

            var picked = d == null ? null : offered.FirstOrDefault(t => t.Id == d.target);
            if (picked == null) { error = $"AI picked an unknown target '{d?.target}'"; return false; }
            if (!Actions.Contains(d.action)) { error = $"AI picked an unknown action '{d.action}'"; return false; }
            if (d.action == "attack_enemy" && (obs.Time < AttackAllowedAfter || picked.Type != "enemy"))
            {
                error = "AI tried to attack when it was not allowed";
                return false;
            }

            AiDecisions++;
            Begin(picked, d.action, d.reason, "AI", obs);
            return true;
        }

        void Fallback(Observation obs)
        {
            var places = offered.Where(t => t.Spot != null).ToList();
            var picked = places.Count > 0 ? places[0] : offered[rng.Next(offered.Count)];
            FallbackDecisions++;
            Begin(picked, Actions[rng.Next(4)], "nearest place not tested yet", "RULES", obs);
        }

        void Begin(Target picked, string chosenAction, string reason, string source, Observation obs)
        {
            target = picked;
            action = chosenAction;
            nextPathTime = 0f;
            hasStep = false;
            reason = (reason ?? "").Replace("\n", " ").Replace("|", "/");
            Log.Add($"{obs.Time:0}s | {source} | {picked.Id} | {chosenAction} | {reason}");
            Debug.Log($"[QAHarness] {source}: go to {picked.Id}, {chosenAction}. Why: {reason}");
            Enter(Phase.Travelling, obs);
        }

        void Finish(string result, Observation obs)
        {
            history.Add($"{target.Id} ({target.Type}), {action}: {result}");
            Enter(Phase.Thinking, obs);
        }

        // ---------- Doing ----------

        AgentAction Travel(Observation obs, float deltaTime)
        {
            Vector3 flat = target.Position - obs.Position;
            float height = Mathf.Abs(flat.y);
            flat.y = 0f;

            if (action == "attack_enemy")
            {
                // Hunting an enemy is exactly what the Hunter already does.
                if (!obs.HasEnemy || obs.Time - phaseStart > TravelTimeout)
                {
                    Finish(obs.HasEnemy ? "fight timed out" : "no enemies left", obs);
                    return default;
                }
                return body.Decide(obs, deltaTime);
            }

            float arriveDistance = target.Type == "enemy" ? 5f : 1.5f;
            if (flat.magnitude < arriveDistance && height < 4f)
            {
                actionYaw = obs.Yaw;
                Enter(Phase.Acting, obs);
                return default;
            }

            if (obs.Time - phaseStart > TravelTimeout)
            {
                if (target.Spot != null) target.Spot.GaveUp = true;
                Finish("could not reach it", obs);
                return default;
            }

            if (obs.Time >= nextPathTime)
            {
                nextPathTime = obs.Time + 0.25f;
                hasStep = WorldSensor.TryGetPathStep(obs.Position, target.Position, out step);
            }

            // Reuse the Hunter's walking by giving it our target instead of an enemy.
            obs.HasEnemy = true;
            obs.EnemyVisible = false;
            obs.EnemyPosition = target.Position;
            obs.HasPathStep = true;
            obs.PathStep = hasStep ? step : target.Position;
            return body.Decide(obs, deltaTime);
        }

        AgentAction Act(Observation obs, float deltaTime)
        {
            float t = obs.Time - phaseStart;
            if (t > ActionSeconds)
            {
                if (target.Spot != null) target.Spot.Visited = true;
                Finish("done", obs);
                return default;
            }

            var a = new AgentAction();
            switch (action)
            {
                case "jump_repeatedly":
                    a.Move = new Vector2(0f, Mathf.Repeat(t, 2f) < 1f ? 1f : -1f);
                    a.Jump = Mathf.Repeat(t, 0.5f) < deltaTime;
                    a.Look = AgentMath.LookToward(obs, actionYaw, 0f, deltaTime);
                    break;
                case "push_into_wall":
                    actionYaw += 40f * deltaTime;   // slide along whatever is in front
                    a.Move = new Vector2(0f, 1f);
                    a.Look = AgentMath.LookToward(obs, actionYaw, 0f, deltaTime);
                    break;
                case "shoot_around":
                    actionYaw += 90f * deltaTime;
                    a.Fire = Mathf.Repeat(t, 0.3f) < 0.15f;
                    a.Look = AgentMath.LookToward(obs, actionYaw, 0f, deltaTime);
                    break;
                default:
                    actionYaw += 90f * deltaTime;
                    a.Look = AgentMath.LookToward(obs, actionYaw, Mathf.Sin(t * 2f) * 30f, deltaTime);
                    break;
            }

            if (a.Move != Vector2.zero &&
                !WorldSensor.IsSafe(obs.Position, AgentMath.WorldDirection(obs, a.Move), 2f))
                a.Move = Vector2.zero;
            return a;
        }
    }
}
