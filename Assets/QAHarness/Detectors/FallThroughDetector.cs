using System.Collections.Generic;
using UnityEngine;

namespace QAHarness
{
    // Player left the level. The harness can't know if an edge is intended (a cliff) or a missing floor,
    // so it records where it happened and asks a human to check. Then it puts the player back and continues.
    public class FallThroughDetector : IDetector
    {
        public float MaxDropBelowSpawn = 25f;
        public float SamePlaceRadius = 6f;

        readonly List<Vector3> reportedPlaces = new List<Vector3>();
        Vector3 lastGrounded;

        public string Name => "FallThroughDetector";

        public void Begin(HarnessContext ctx) => lastGrounded = ctx.SpawnPosition;
        public void End(HarnessContext ctx) { }

        public void Tick(HarnessContext ctx)
        {
            Vector3 pos = ctx.Adapter.Player.position;
            if (pos.y > ctx.SpawnPosition.y - MaxDropBelowSpawn)
            {
                if (WorldSensor.HasGround(pos, 1.5f)) lastGrounded = pos;
                return;
            }

            if (!reportedPlaces.Exists(p => Vector3.Distance(p, lastGrounded) < SamePlaceRadius))
            {
                reportedPlaces.Add(lastGrounded);
                ctx.Report(new BugReport
                {
                    Title = "Player left the level",
                    Severity = "Needs review",
                    Category = "Collision / Level geometry",
                    Detector = Name,
                    Origin = lastGrounded,
                    Expected = "Player stays on the level, unless this edge is meant to be open.",
                    Actual = $"Player last stood at {lastGrounded} and then fell more than {MaxDropBelowSpawn}m. " +
                             "Check that spot: open cliff (by design) or missing floor (bug)?"
                });
            }

            ctx.Adapter.Teleport(ctx.SpawnPosition);
            lastGrounded = ctx.SpawnPosition;
        }
    }
}
