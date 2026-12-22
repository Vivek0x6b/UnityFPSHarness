using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace QAHarness
{
    // Splits the walkable level into spots and tracks which ones the player has visited.
    // Used to compare agents fairly, and to tell the AI what has not been tested yet.
    public class CoverageMap
    {
        public class Spot
        {
            public string Id;
            public Vector3 Position;
            public bool Visited;
            public bool GaveUp;      // tried to reach it and failed
        }

        const float CellSize = 5f;
        const float VisitRadius = 3f;
        const int MaxSpots = 3000;

        public readonly List<Spot> Spots = new List<Spot>();
        public bool HitLimit => Spots.Count >= MaxSpots;   // if true, the percentage is not reliable

        public CoverageMap(Vector3 start)
        {
            var mesh = NavMesh.CalculateTriangulation();
            if (mesh.vertices.Length == 0) return;

            var filter = FindFilter(start);
            if (!NavMesh.SamplePosition(start, out var startHit, 4f, filter)) return;

            // One candidate per grid cell, taken from points on the walkable triangles.
            var used = new HashSet<Vector3Int>();
            var path = new NavMeshPath();
            for (int i = 0; i + 2 < mesh.indices.Length && Spots.Count < MaxSpots; i += 3)
            {
                Vector3 a = mesh.vertices[mesh.indices[i]];
                Vector3 b = mesh.vertices[mesh.indices[i + 1]];
                Vector3 c = mesh.vertices[mesh.indices[i + 2]];
                float longest = Mathf.Max(Vector3.Distance(a, b), Vector3.Distance(b, c), Vector3.Distance(a, c));
                int steps = Mathf.Clamp(Mathf.CeilToInt(longest / (CellSize * 0.5f)), 1, 40);

                for (int u = 0; u <= steps && Spots.Count < MaxSpots; u++)
                for (int v = 0; v <= steps - u && Spots.Count < MaxSpots; v++)
                {
                    Vector3 point = a + (b - a) * ((float)u / steps) + (c - a) * ((float)v / steps);
                    var cell = new Vector3Int(Mathf.FloorToInt(point.x / CellSize), Mathf.FloorToInt(point.y / 4f), Mathf.FloorToInt(point.z / CellSize));
                    if (!used.Add(cell)) continue;

                    // Only count places that can really be walked to from the start.
                    if (!NavMesh.CalculatePath(startHit.position, point, filter, path)) continue;
                    if (path.status != NavMeshPathStatus.PathComplete) continue;
                    Spots.Add(new Spot { Id = "S" + (Spots.Count + 1), Position = point });
                }
            }
        }

        static NavMeshQueryFilter FindFilter(Vector3 near)
        {
            var filter = new NavMeshQueryFilter { areaMask = NavMesh.AllAreas };
            for (int i = 0; i < NavMesh.GetSettingsCount(); i++)
            {
                filter.agentTypeID = NavMesh.GetSettingsByIndex(i).agentTypeID;
                if (NavMesh.SamplePosition(near, out _, 4f, filter)) break;
            }
            return filter;
        }

        public void MarkVisited(Vector3 position)
        {
            foreach (var s in Spots)
            {
                if (s.Visited) continue;
                Vector3 d = s.Position - position;
                if (Mathf.Abs(d.y) < 3f && new Vector2(d.x, d.z).magnitude < VisitRadius) s.Visited = true;
            }
        }

        public int VisitedCount
        {
            get
            {
                int n = 0;
                foreach (var s in Spots) if (s.Visited) n++;
                return n;
            }
        }

        public float Percent => Spots.Count == 0 ? 0f : 100f * VisitedCount / Spots.Count;
    }
}
