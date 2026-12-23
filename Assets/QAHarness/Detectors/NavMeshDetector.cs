using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

namespace QAHarness
{
    // Enemies that walk with a NavMeshAgent need to stand on a NavMesh. Without one they stay in place,
    // and Unity only logs a warning, so it is easy to miss.
    public class NavMeshDetector : IDetector
    {
        const float WaitSeconds = 3f;   // agents may need a moment after spawning

        bool reported;
        public string Name => "NavMeshDetector";

        public void Begin(HarnessContext ctx) { }

        public void Tick(HarnessContext ctx)
        {
            if (reported || ctx.SessionTime < WaitSeconds) return;
            reported = true;   // checked once per session

            var agents = Object.FindObjectsByType<NavMeshAgent>(FindObjectsSortMode.None)
                .Where(a => a.isActiveAndEnabled).ToList();
            List<NavMeshAgent> lost = agents.Where(a => !a.isOnNavMesh).ToList();
            if (lost.Count == 0) return;

            bool noMesh = NavMesh.CalculateTriangulation().vertices.Length == 0;
            ctx.Report(new BugReport
            {
                Title = $"{lost.Count} of {agents.Count} moving characters are not on a NavMesh",
                Severity = "Major",
                Category = "AI navigation",
                Detector = Name,
                Expected = "Every active NavMeshAgent stands on a NavMesh, so it can walk.",
                Actual = noMesh
                    ? "The level has no NavMesh at all, so none of them can walk."
                    : "These characters are outside the NavMesh and can't walk.",
                ExtraDetails = "First ones: " + string.Join(", ", lost.Take(5).Select(a => $"{a.name} at {a.transform.position}"))
            });
        }

        public void End(HarnessContext ctx) { }
    }
}
