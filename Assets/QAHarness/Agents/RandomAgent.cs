using UnityEngine;

namespace QAHarness
{
    // Monkey tester: picks random inputs from a seed.
    // Turns by a chosen angle, stops turning, then walks, sprints, jumps and shoots.
    public class RandomAgent : IAgent
    {
        const float TurnPixelsPerSecond = 240f;
        const float MaxTurnSeconds = 1f;

        System.Random rng;
        Vector2 move;
        bool sprint;
        bool fire;
        bool jumpPending;
        float nextDecisionTime;

        float turnTarget;      // degrees to turn, sign gives the direction
        float turned;          // degrees turned so far
        float turnDeadline;
        float lastYaw;

        const float LevelPixelsPerSecond = 180f;
        bool leveling;
        Vector3 lastPosition;
        float blockedTime;
        float pitchSign = 1f;  // some games invert vertical look, so this is learned
        float pitchCheckTime;
        float pitchAtCheck;

        public string Name => "RandomAgent";

        public void Reset(int seed)
        {
            rng = new System.Random(seed);
            move = Vector2.zero;
            sprint = fire = jumpPending = false;
            nextDecisionTime = 0f;
            turnTarget = turned = turnDeadline = 0f;
            leveling = false;
            pitchSign = 1f;
            blockedTime = 0f;
        }

        float Range(float min, float max) => min + (float)rng.NextDouble() * (max - min);
        float Side() => rng.NextDouble() < 0.5 ? -1f : 1f;

        // Brings the camera back to level. Flips direction if the angle is getting worse.
        float LevelCamera(Observation obs, float deltaTime)
        {
            float off = Mathf.Abs(obs.CameraPitch);
            if (!leveling && off > 10f)
            {
                leveling = true;
                pitchAtCheck = off;
                pitchCheckTime = obs.Time + 0.3f;
            }
            if (off < 4f) leveling = false;
            if (!leveling) return 0f;

            if (obs.Time >= pitchCheckTime)
            {
                if (off >= pitchAtCheck - 0.1f) pitchSign = -pitchSign;
                pitchAtCheck = off;
                pitchCheckTime = obs.Time + 0.3f;
            }
            return -Mathf.Sign(obs.CameraPitch) * pitchSign * LevelPixelsPerSecond * deltaTime;
        }

        public AgentAction Decide(Observation obs, float deltaTime)
        {
            float yaw = Mathf.Atan2(obs.Forward.x, obs.Forward.z) * Mathf.Rad2Deg;

            // Walking but not getting anywhere: turn well away from the wall.
            float speed = deltaTime > 0f ? Vector3.Distance(obs.Position, lastPosition) / deltaTime : 0f;
            lastPosition = obs.Position;
            blockedTime = move != Vector2.zero && speed < 0.5f ? blockedTime + deltaTime : 0f;
            bool blocked = blockedTime > 0.8f;

            if (blocked || obs.Time >= nextDecisionTime)
            {
                blockedTime = 0f;
                nextDecisionTime = obs.Time + Range(1.5f, 3.5f);

                double r = rng.NextDouble();
                if (r < 0.65) move = new Vector2(0f, 1f);
                else if (r < 0.80) move = new Vector2(Side(), 0f);
                else if (r < 0.90) move = new Vector2(Side(), 1f);
                else move = new Vector2(0f, -1f);

                turnTarget = blocked ? Side() * Range(90f, 180f) : Range(-120f, 120f);
                turned = 0f;
                turnDeadline = obs.Time + MaxTurnSeconds;
                lastYaw = yaw;

                sprint = rng.NextDouble() < 0.3;
                fire = rng.NextDouble() < 0.3;
                jumpPending = rng.NextDouble() < 0.3;
            }

            // Measure the real rotation, so this works at any mouse sensitivity.
            turned += Mathf.DeltaAngle(lastYaw, yaw);
            lastYaw = yaw;
            bool turning = Mathf.Abs(turned) < Mathf.Abs(turnTarget) && obs.Time < turnDeadline;

            var action = new AgentAction
            {
                Move = move,
                Look = new Vector2(
                    turning ? Mathf.Sign(turnTarget) * TurnPixelsPerSecond * deltaTime : 0f,
                    LevelCamera(obs, deltaTime)),
                Sprint = sprint,
                Fire = fire,
                Jump = jumpPending   // a jump is a single press, not held
            };
            jumpPending = false;
            return action;
        }
    }
}
