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

        public string Name => "RandomAgent";

        public void Reset(int seed)
        {
            rng = new System.Random(seed);
            move = Vector2.zero;
            sprint = fire = jumpPending = false;
            nextDecisionTime = 0f;
            turnTarget = turned = turnDeadline = 0f;
        }

        float Range(float min, float max) => min + (float)rng.NextDouble() * (max - min);
        float Side() => rng.NextDouble() < 0.5 ? -1f : 1f;

        public AgentAction Decide(Observation obs, float deltaTime)
        {
            float yaw = Mathf.Atan2(obs.Forward.x, obs.Forward.z) * Mathf.Rad2Deg;

            if (obs.Time >= nextDecisionTime)
            {
                nextDecisionTime = obs.Time + Range(1.5f, 3.5f);

                double r = rng.NextDouble();
                if (r < 0.65) move = new Vector2(0f, 1f);
                else if (r < 0.80) move = new Vector2(Side(), 0f);
                else if (r < 0.90) move = new Vector2(Side(), 1f);
                else move = new Vector2(0f, -1f);

                turnTarget = Range(-120f, 120f);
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
                Look = turning
                    ? new Vector2(Mathf.Sign(turnTarget) * TurnPixelsPerSecond * deltaTime, 0f)
                    : Vector2.zero,
                Sprint = sprint,
                Fire = fire,
                Jump = jumpPending   // a jump is a single press, not held
            };
            jumpPending = false;
            return action;
        }
    }
}
