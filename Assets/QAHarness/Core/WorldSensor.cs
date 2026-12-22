using UnityEngine;
using UnityEngine.AI;

namespace QAHarness
{
    // Generic senses that work in any Unity game: floor checks and routes on the NavMesh.
    public static class WorldSensor
    {
        const int Layers = Physics.DefaultRaycastLayers;

        public static bool HasGround(Vector3 position, float maxDrop)
        {
            return Physics.Raycast(position + Vector3.up, Vector3.down, maxDrop + 1f, Layers, QueryTriggerInteraction.Ignore);
        }

        // True if there is floor a short way ahead in this direction.
        public static bool IsSafe(Vector3 position, Vector3 direction, float distance)
        {
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.001f) return true;
            direction.Normalize();
            for (float d = 1f; d <= distance; d += 1f)
                if (!HasGround(position + direction * d, 4f)) return false;
            return true;
        }

        public static bool TryGetPathStep(Vector3 from, Vector3 to, out Vector3 step)
        {
            step = to;
            for (int i = 0; i < NavMesh.GetSettingsCount(); i++)
            {
                var filter = new NavMeshQueryFilter
                {
                    agentTypeID = NavMesh.GetSettingsByIndex(i).agentTypeID,
                    areaMask = NavMesh.AllAreas
                };
                if (!NavMesh.SamplePosition(from, out var start, 4f, filter)) continue;
                if (!NavMesh.SamplePosition(to, out var end, 8f, filter)) continue;

                var path = new NavMeshPath();
                if (!NavMesh.CalculatePath(start.position, end.position, filter, path)) continue;

                foreach (var corner in path.corners)
                {
                    Vector3 flat = corner - from;
                    flat.y = 0f;
                    if (flat.magnitude < 1f) continue;
                    step = corner;
                    return true;
                }
            }
            return false;
        }
    }
}
