using System.Collections.Generic;
using UnityEngine;

namespace QAHarness
{
    // Checks two rules that hold in almost every shooter: with nothing under your feet you fall,
    // and you can't start a new jump in the air. It looks for the floor itself instead of asking the game,
    // because the game's own ground check may be the thing that is broken.
    public class MovementDetector : IDetector
    {
        const float StillSpeed = 0.3f;        // m/s up or down that still counts as hanging
        const float MinHang = 0.25f;          // the top of a normal jump is much shorter than this
        const float LongHang = 1f;
        const float JumpKick = 1.2f;          // m/s gained upward in one frame, gravity alone only takes speed away
        const float FloorReach = 0.4f;        // floor this close below the feet still counts
        const int MaxPerType = 3;             // small problems are reported once, because they are the same everywhere
        const float SamePlaceRadius = 3f;

        CharacterController body;
        float lastY;
        float lastSpeed;
        float airTime;
        float hang;
        float jumpPressedAt = -10f;
        bool jumpWasDown;
        int jumpsInHang;
        bool longReported;
        bool kicked;
        float kickSpeed;
        float kickAirTime;
        readonly Dictionary<string, List<Vector3>> reported = new Dictionary<string, List<Vector3>>();

        public string Name => "MovementDetector";
        public bool OnFloor => airTime <= 0f;
        public float HangSeconds => hang;     // how long the player has been hanging right now

        public void Begin(HarnessContext ctx)
        {
            body = ctx.Adapter.Player.GetComponentInChildren<CharacterController>();
            lastY = ctx.Adapter.Player.position.y;
        }

        public void Tick(HarnessContext ctx)
        {
            if (body == null || Time.deltaTime <= 0f || ctx.Adapter.CanFly) return;

            bool jumpDown = ctx.CurrentAction.Jump;
            bool newPress = jumpDown && !jumpWasDown;
            jumpWasDown = jumpDown;
            if (newPress) jumpPressedAt = ctx.SessionTime;

            float y = ctx.Adapter.Player.position.y;
            float speed = (y - lastY) / Time.deltaTime;
            lastY = y;

            if (Mathf.Abs(speed) > 40f || HasFloor(ctx.Adapter.Player))   // very fast means the player was teleported
            {
                EndHang(ctx);
                airTime = 0f;
                lastSpeed = 0f;
                kicked = false;
                return;
            }

            bool jumpedAgain = airTime > 0.15f && speed - lastSpeed > JumpKick && speed < 12f
                               && ctx.SessionTime - jumpPressedAt < 0.25f;

            // Climbing a small step also looks like a kick, but it lasts one frame. A real jump keeps going up.
            if (kicked && speed > kickSpeed * 0.7f)
                Report(ctx, "air jump", "Major", "Player can jump again in the air",
                    "A jump only starts from the ground.",
                    $"After {kickAirTime:0.0} s in the air, pressing jump pushed the player up again at {kickSpeed:0.0} m/s.");
            kicked = jumpedAgain;
            kickSpeed = speed;
            kickAirTime = airTime;

            airTime += Time.deltaTime;
            lastSpeed = speed;

            if (Mathf.Abs(speed) < StillSpeed && airTime > 0.05f)
            {
                hang += Time.deltaTime;
                if (newPress) jumpsInHang++;
                if (hang >= LongHang && !longReported)
                {
                    longReported = true;
                    Report(ctx, "long hang", "Major", "Player stays in the air without touching the ground",
                        "With nothing under the feet, the player falls.",
                        $"The player stayed at the same height for more than {LongHang:0} second. Jump was pressed {jumpsInHang} times during it.");
                }
            }
            else EndHang(ctx);
        }

        public void End(HarnessContext ctx) { }

        void EndHang(HarnessContext ctx)
        {
            if (hang >= MinHang && !longReported)
            {
                bool ceiling = HitsCeiling(ctx.Adapter.Player);
                Report(ctx, ceiling ? "ceiling hang" : "short hang", "Minor",
                    ceiling ? "Player hangs at the ceiling after a jump" : "Player hangs in the air for a moment",
                    "The player starts falling right away.",
                    $"The player stayed at the same height for {hang:0.00} s with nothing under the feet.");
            }
            hang = 0f;
            jumpsInHang = 0;
            longReported = false;
        }

        // Rays from inside the body, almost as wide as the player. Things that only touch the side are not floor.
        bool HasFloor(Transform player)
        {
            var b = body.bounds;
            var from = new Vector3(b.center.x, b.min.y + body.radius, b.center.z);
            float reach = body.radius + FloorReach;
            if (Hit(player, from, Vector3.down, reach) != null) return true;

            // Enough rays that standing on the very corner of a crate still counts as standing.
            const int rays = 24;
            for (int i = 0; i < rays; i++)
            {
                float angle = i * 2f * Mathf.PI / rays;
                var side = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                if (Hit(player, from + side * (body.radius * 0.95f), Vector3.down, reach) != null) return true;
                if (Hit(player, from + side * (body.radius * 0.5f), Vector3.down, reach) != null) return true;
            }
            return false;
        }

        bool HitsCeiling(Transform player)
        {
            var b = body.bounds;
            return Hit(player, b.center, Vector3.up, b.extents.y + 0.4f) != null;
        }

        string TouchedObjects(Transform player)
        {
            var names = new List<string>();
            var b = body.bounds;
            var low = new Vector3(b.center.x, b.min.y + body.radius, b.center.z);
            for (int i = 0; i < 8; i++)
            {
                float angle = i * Mathf.PI / 4f;
                var hit = Hit(player, low, new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)), body.radius + 0.5f);
                if (hit == null) continue;
                string text = $"{hit.name} (layer {LayerMask.LayerToName(hit.gameObject.layer)})";
                if (!names.Contains(text)) names.Add(text);
            }
            return names.Count == 0 ? "nothing" : string.Join(", ", names);
        }

        static Collider Hit(Transform player, Vector3 from, Vector3 direction, float distance)
        {
            foreach (var hit in Physics.RaycastAll(from, direction, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                if (!hit.collider.transform.IsChildOf(player)) return hit.collider;
            return null;
        }

        void Report(HarnessContext ctx, string type, string severity, string title, string expected, string actual)
        {
            if (!reported.TryGetValue(type, out var places)) reported[type] = places = new List<Vector3>();
            Vector3 here = ctx.Adapter.Player.position;
            if (places.Count >= (severity == "Minor" ? 1 : MaxPerType) || places.Exists(p => Vector3.Distance(p, here) < SamePlaceRadius)) return;
            places.Add(here);
            ctx.Report(new BugReport
            {
                Title = title,
                Severity = severity,
                Category = "Player movement",
                Detector = Name,
                Expected = expected,
                Actual = actual,
                ExtraDetails = "Beside the player's feet: " + TouchedObjects(ctx.Adapter.Player)
            });
        }
    }
}
