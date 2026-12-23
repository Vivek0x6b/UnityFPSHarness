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

        public static bool HasLowCeiling(Vector3 floor) =>
            Physics.Raycast(floor + Vector3.up, Vector3.up, 2.3f, Layers, QueryTriggerInteraction.Ignore);

        // Finds a walkable point next to a position that can really be reached on foot.
        public static bool TryReach(Vector3 from, Vector3 to, float radius, out Vector3 point)
        {
            point = to;
            for (int i = 0; i < NavMesh.GetSettingsCount(); i++)
            {
                var filter = new NavMeshQueryFilter
                {
                    agentTypeID = NavMesh.GetSettingsByIndex(i).agentTypeID,
                    areaMask = NavMesh.AllAreas
                };
                if (!NavMesh.SamplePosition(from, out var start, 4f, filter)) continue;
                if (!NavMesh.SamplePosition(to, out var end, radius, filter)) continue;
                var path = new NavMeshPath();
                if (!NavMesh.CalculatePath(start.position, end.position, filter, path)) continue;
                if (path.status != NavMeshPathStatus.PathComplete) continue;
                point = end.position;
                return true;
            }
            return false;
        }

        // Describes the shape of a place in words, so an AI has something to reason about.
        public static string Describe(Vector3 position)
        {
            Vector3 eye = position + Vector3.up;
            var sides = new[] { Vector3.forward, Vector3.right, Vector3.back, Vector3.left };
            var wall = new bool[4];
            int walls = 0, drops = 0;
            for (int i = 0; i < 4; i++)
            {
                wall[i] = Physics.Raycast(eye, sides[i], 2.5f, Layers, QueryTriggerInteraction.Ignore);
                if (wall[i]) walls++;
                else if (!HasGround(position + sides[i] * 2.5f, 4f)) drops++;
            }
            bool lowCeiling = Physics.Raycast(eye, Vector3.up, 2.5f, Layers, QueryTriggerInteraction.Ignore);

            string text;
            if (walls >= 3) text = "dead end";
            else if (walls == 2) text = wall[0] == wall[2] ? "narrow passage" : "corner";
            else if (walls == 1) text = "beside a wall";
            else text = "open floor";
            if (drops > 0) text += ", next to a drop";
            if (lowCeiling) text += ", low ceiling";
            return text;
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
