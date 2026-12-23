using System.Collections.Generic;
using UnityEngine;

namespace QAHarness
{
    // Player pushes toward at least 3 of 4 world directions but barely moves.
    // A normal corner only blocks about a quarter of directions, so it is not reported.
    public class StuckDetector : IDetector
    {
        public float WindowSeconds = 6f;
        public float MinDistance = 0.5f;
        public float SecondsPerDirection = 0.5f;
        public float SamePlaceRadius = 3f;   // report each place once, not every few seconds

        const float MinPush = 0.2f;          // quick back and forth is the agent hesitating, not pushing

        readonly float[] pushed = new float[4];
        int pushSide = -1;
        float pushTime;
        Vector3 anchor;
        float anchorTime;
        readonly List<Vector3> reportedPlaces = new List<Vector3>();

        public string Name => "StuckDetector";

        public void Begin(HarnessContext ctx) => ResetWindow(ctx);
        public void End(HarnessContext ctx) { }

        void ResetWindow(HarnessContext ctx)
        {
            anchor = ctx.Adapter.Player.position;
            anchorTime = ctx.SessionTime;
            System.Array.Clear(pushed, 0, pushed.Length);
        }

        public void Tick(HarnessContext ctx)
        {
            var player = ctx.Adapter.Player;
            // Ignore height, because jumping on the spot is still being stuck.
            Vector3 moved = player.position - anchor;
            if (new Vector2(moved.x, moved.z).magnitude > MinDistance || Mathf.Abs(moved.y) > 4f)
            {
                ResetWindow(ctx);
                return;
            }

            var move = ctx.CurrentAction.Move;
            if (move.magnitude > 0.5f)
            {
                Vector3 dir = player.right * move.x + player.forward * move.y;
                float angle = Mathf.Repeat(Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg, 360f);
                int side = Mathf.Min(3, (int)(angle / 90f));
                pushTime = side == pushSide ? pushTime + Time.deltaTime : 0f;
                pushSide = side;
                if (pushTime >= MinPush) pushed[side] += Time.deltaTime;
            }
            else pushSide = -1;

            int directions = 0;
            foreach (float s in pushed) if (s >= SecondsPerDirection) directions++;

            float elapsed = ctx.SessionTime - anchorTime;
            if (elapsed < WindowSeconds || directions < 3) return;
            if (reportedPlaces.Exists(p => Vector3.Distance(p, player.position) < SamePlaceRadius)) return;

            reportedPlaces.Add(player.position);
            ctx.Report(new BugReport
            {
                Title = "Player appears stuck",
                Severity = "Major",
                Category = "Collision / Level geometry",
                Detector = Name,
                Expected = "Player can move away when pushing in different directions.",
                Actual = $"Player pushed toward {directions} of 4 directions over {elapsed:0.0}s and stayed within {MinDistance}m."
            });
            ResetWindow(ctx);
        }
    }
}
