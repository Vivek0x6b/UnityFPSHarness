using UnityEngine;

namespace QAHarness
{
    // Shared aiming and movement helpers for agents.
    public static class AgentMath
    {
        // Mouse movement that turns the camera toward a yaw and pitch.
        public static Vector2 LookToward(Observation obs, float yaw, float pitch, float deltaTime)
        {
            const float maxDegreesPerSecond = 240f;
            float max = maxDegreesPerSecond * deltaTime;
            float dx = Mathf.Clamp(Mathf.DeltaAngle(obs.Yaw, yaw) * 0.25f, -max, max);
            float dy = Mathf.Clamp((pitch - obs.CameraPitch) * 0.25f, -max, max);
            return new Vector2(ToPixels(dx, obs.YawPerPixel), ToPixels(dy, obs.PitchPerPixel));
        }

        static float ToPixels(float degrees, float perPixel) =>
            Mathf.Abs(perPixel) < 0.0001f ? 0f : degrees / perPixel;

        public static float YawTo(Vector3 from, Vector3 to) =>
            Mathf.Atan2(to.x - from.x, to.z - from.z) * Mathf.Rad2Deg;

        public static float PitchTo(Vector3 from, Vector3 to)
        {
            Vector3 d = to - from;
            return Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg;
        }

        public static Vector3 WorldDirection(Observation obs, Vector2 move)
        {
            Vector3 right = Vector3.Cross(Vector3.up, obs.Forward);
            return right * move.x + obs.Forward * move.y;
        }
    }
}
