using UnityEngine;

namespace QAHarness
{
    // What an agent wants to do this frame. Every agent returns this.
    public struct AgentAction
    {
        public Vector2 Move;   // x = strafe, y = forward/back, each -1..1
        public Vector2 Look;   // mouse movement in pixels this frame
        public bool Jump;
        public bool Fire;
        public bool Sprint;
        public bool Reload;
        public bool Crouch;

        public string KeysText => $"move=({Move.x:0.0},{Move.y:0.0}) jump={Jump} fire={Fire} sprint={Sprint}{(Crouch ? " crouch=True" : "")}";

        public override string ToString()
        {
            return $"move=({Move.x:0.0},{Move.y:0.0}) look=({Look.x:0.0},{Look.y:0.0}) jump={Jump} fire={Fire} sprint={Sprint}";
        }
    }

    // What an agent can see about the game each frame.
    public struct Observation
    {
        public Vector3 Position;
        public Vector3 EyePosition;
        public Vector3 Forward;
        public float CameraPitch;       // degrees, 0 = level, negative = looking down
        public float Health;
        public float MaxHealth;
        public float Time;
        public int ReportCount;         // bug reports so far
        public float HangSeconds;       // how long the player has been hanging in the air right now

        public float YawPerPixel;       // degrees per mouse pixel, measured by the self-test
        public float PitchPerPixel;     // negative if the game inverts vertical look

        public bool HasEnemy;
        public bool EnemyVisible;
        public Vector3 EnemyPosition;
        public bool HasPathStep;        // next point on a walkable route to the enemy
        public Vector3 PathStep;

        public float Yaw => Mathf.Atan2(Forward.x, Forward.z) * Mathf.Rad2Deg;
    }

    // Plug in any "player brain" by implementing this.
    public interface IAgent
    {
        string Name { get; }
        void Reset(int seed);
        AgentAction Decide(Observation obs, float deltaTime);
    }
}
