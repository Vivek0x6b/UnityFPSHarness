using UnityEngine;

namespace QAHarness
{
    // Monkey tester: random inputs from a seed. It does not avoid edges on purpose,
    // because walking where nobody should walk is how holes in a level are found.
    public class RandomAgent : IAgent
    {
        System.Random rng;
        Vector2 move;
        bool sprint;
        bool fire;
        bool jumpPending;
        float nextDecisionTime;
        float targetYaw;
        Vector3 lastPosition;
        float blockedTime;

        public string Name => "RandomAgent";

        public void Reset(int seed)
        {
            rng = new System.Random(seed);
            move = Vector2.zero;
            sprint = fire = jumpPending = false;
            nextDecisionTime = 0f;
            blockedTime = 0f;
        }

        float Range(float min, float max) => min + (float)rng.NextDouble() * (max - min);
        float Side() => rng.NextDouble() < 0.5 ? -1f : 1f;

        public AgentAction Decide(Observation obs, float deltaTime)
        {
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

                targetYaw = obs.Yaw + (blocked ? Side() * Range(90f, 180f) : Range(-120f, 120f));
                sprint = rng.NextDouble() < 0.3;
                fire = rng.NextDouble() < 0.3;
                jumpPending = rng.NextDouble() < 0.3;
            }

            var action = new AgentAction
            {
                Move = move,
                Look = AgentMath.LookToward(obs, targetYaw, 0f, deltaTime),
                Sprint = sprint,
                Fire = fire,
                Jump = jumpPending   // a jump is a single press, not held
            };
            jumpPending = false;
            return action;
        }
    }
}
