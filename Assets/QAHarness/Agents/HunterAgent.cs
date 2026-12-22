using UnityEngine;

namespace QAHarness
{
    // Plays with a goal: walk to the nearest enemy, aim, shoot, keep moving, stay away from edges.
    public class HunterAgent : IAgent
    {
        const float FightDistance = 12f;

        readonly RandomAgent wander = new RandomAgent();
        System.Random rng;
        float strafe = 1f;
        float nextStrafeSwitch;
        float unstickUntil;
        Vector2 unstickMove;
        bool unstickJump;
        Vector2 lastMove;
        Vector3 lastPosition;
        float blockedTime;

        public string Name => "HunterAgent";

        public void Reset(int seed)
        {
            rng = new System.Random(seed);
            wander.Reset(seed);
            nextStrafeSwitch = 0f;
            unstickUntil = 0f;
            blockedTime = 0f;
            lastMove = Vector2.zero;
        }

        public AgentAction Decide(Observation obs, float deltaTime)
        {
            AgentAction action;
            if (obs.HasEnemy && obs.EnemyVisible) action = Fight(obs, deltaTime);
            else if (obs.HasEnemy && obs.HasPathStep) action = Approach(obs, deltaTime);
            else action = wander.Decide(obs, deltaTime);

            Unstick(obs, deltaTime, ref action);
            AvoidEdges(obs, ref action);
            lastMove = action.Move;
            return action;
        }

        AgentAction Fight(Observation obs, float deltaTime)
        {
            float yaw = AgentMath.YawTo(obs.EyePosition, obs.EnemyPosition);
            float pitch = AgentMath.PitchTo(obs.EyePosition, obs.EnemyPosition);
            bool onTarget = Mathf.Abs(Mathf.DeltaAngle(obs.Yaw, yaw)) < 4f && Mathf.Abs(pitch - obs.CameraPitch) < 4f;

            if (obs.Time >= nextStrafeSwitch)
            {
                nextStrafeSwitch = obs.Time + 0.8f + (float)rng.NextDouble();
                strafe = -strafe;
            }

            bool far = Vector3.Distance(obs.Position, obs.EnemyPosition) > FightDistance;
            return new AgentAction
            {
                Move = new Vector2(strafe, far ? 1f : 0f),
                Look = AgentMath.LookToward(obs, yaw, pitch, deltaTime),
                Fire = onTarget && Mathf.Repeat(obs.Time, 0.25f) < 0.15f   // repeated clicks work for every weapon type
            };
        }

        AgentAction Approach(Observation obs, float deltaTime)
        {
            float yaw = AgentMath.YawTo(obs.Position, obs.PathStep);
            bool facing = Mathf.Abs(Mathf.DeltaAngle(obs.Yaw, yaw)) < 30f;
            return new AgentAction
            {
                Move = facing ? new Vector2(0f, 1f) : Vector2.zero,
                Sprint = facing && Vector3.Distance(obs.Position, obs.PathStep) > 6f,
                Look = AgentMath.LookToward(obs, yaw, 0f, deltaTime)
            };
        }

        void Unstick(Observation obs, float deltaTime, ref AgentAction action)
        {
            float speed = deltaTime > 0f ? Vector3.Distance(obs.Position, lastPosition) / deltaTime : 0f;
            lastPosition = obs.Position;
            blockedTime = lastMove != Vector2.zero && speed < 0.5f ? blockedTime + deltaTime : 0f;

            if (blockedTime > 1f)
            {
                blockedTime = 0f;
                unstickUntil = obs.Time + 0.7f;
                unstickMove = new Vector2(rng.NextDouble() < 0.5 ? -1f : 1f, rng.NextDouble() < 0.5 ? -1f : 1f);
                unstickJump = true;
            }
            if (obs.Time >= unstickUntil) return;

            action.Move = unstickMove;
            action.Jump = unstickJump;
            unstickJump = false;
        }

        void AvoidEdges(Observation obs, ref AgentAction action)
        {
            if (action.Move == Vector2.zero) return;
            float lookAhead = action.Sprint || action.Jump ? 5f : 2f;
            if (WorldSensor.IsSafe(obs.Position, AgentMath.WorldDirection(obs, action.Move), lookAhead)) return;

            action.Jump = false;
            action.Sprint = false;
            if (WorldSensor.IsSafe(obs.Position, AgentMath.WorldDirection(obs, action.Move), 2f)) return;
            foreach (var option in new[] { new Vector2(-action.Move.x, action.Move.y), -action.Move })
            {
                if (!WorldSensor.IsSafe(obs.Position, AgentMath.WorldDirection(obs, option), 2f)) continue;
                action.Move = option;
                return;
            }
            action.Move = Vector2.zero;
        }
    }
}
