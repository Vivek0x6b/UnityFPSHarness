using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace QAHarness
{
    // Breaks the running game in 5 known ways to measure the harness itself.
    // Nothing is saved to the project. The same seed gives the same places for every agent.
    // "Reached" shows how well the agent explores, "caught" shows how well the detectors work.
    public class PlantedBugs : IDisposable
    {
        class Bug
        {
            public string Name;
            public string Detector;       // which detector should report it
            public float ReportWindow;    // seconds allowed between trigger and report
            public Vector3 Position;
            public bool Reached;
            public float ReachedAt;
            public bool Caught;
            public Action Start;
            public Action Undo;
            public float UndoAfter;
            public bool Undone;
        }

        const float TourStart = 6f;
        const float TourStep = 22f;
        const float TriggerRadius = 2.5f;

        readonly List<Bug> bugs = new List<Bug>();
        readonly IGameAdapter adapter;
        readonly List<GameObject> walls = new List<GameObject>();
        Collider floor;
        readonly bool tour;      // detector check: take the player to every bug, one after another
        int tourIndex;
        float nextTourTime = TourStart;

        public int Total => bugs.Count;
        public int Reached => bugs.Count(b => b.Reached);
        public int Caught => bugs.Count(b => b.Caught);
        public int OtherReports { get; private set; }

        public PlantedBugs(IGameAdapter adapter, CoverageMap map, Vector3 spawn, int seed, bool tour)
        {
            this.tour = tour;
            this.adapter = adapter;
            Add("Missing floor", "FallThroughDetector", 15f, RemoveFloor, RestoreFloor, 5f);
            Add("Invisible trap", "StuckDetector", 20f, BuildTrap, RemoveTrap, 18f);
            Add("Health above max", "HealthDetector", 2f, () => adapter.BreakHealth(true), () => adapter.BreakHealth(false), 2f);
            Add("Script error", "ConsoleErrorDetector", 2f, () => new GameObject("Planted script error").AddComponent<PlantedScriptError>(), null, 0f);
            Add("Freeze", "FrameHitchDetector", 2f, () => System.Threading.Thread.Sleep(400), null, 0f);
            Place(map, spawn, seed);
        }

        void Add(string name, string detector, float window, Action start, Action undo, float undoAfter)
        {
            bugs.Add(new Bug { Name = name, Detector = detector, ReportWindow = window, Start = start, Undo = undo, UndoAfter = undoAfter });
        }

        // Spread the bugs over the level, away from the start and from each other.
        void Place(CoverageMap map, Vector3 spawn, int seed)
        {
            var rng = new System.Random(seed);
            var spots = map.Spots.Where(s => Vector3.Distance(s.Position, spawn) > 10f).OrderBy(_ => rng.Next()).ToList();
            var chosen = new List<Vector3>();
            for (float spacing = 15f; spacing > 2f && chosen.Count < bugs.Count; spacing -= 3f)
                foreach (var s in spots)
                {
                    if (chosen.Count == bugs.Count) break;
                    if (chosen.All(c => Vector3.Distance(c, s.Position) > spacing)) chosen.Add(s.Position);
                }

            while (bugs.Count > chosen.Count) bugs.RemoveAt(bugs.Count - 1);
            for (int i = 0; i < bugs.Count; i++) bugs[i].Position = chosen[i];
        }

        public void Tick(HarnessContext ctx)
        {
            if (tour && ctx.SessionTime >= nextTourTime)
            {
                if (tourIndex >= bugs.Count) { ctx.RequestStop("Detector check done"); return; }
                nextTourTime = ctx.SessionTime + TourStep;
                adapter.Teleport(bugs[tourIndex++].Position + Vector3.up * 0.1f);
            }

            Vector3 p = adapter.Player.position;
            foreach (var b in bugs)
            {
                if (!b.Reached)
                {
                    if (tour && bugs.IndexOf(b) != tourIndex - 1) continue;   // one at a time, so results are clear
                    Vector3 d = b.Position - p;
                    if (Mathf.Abs(d.y) < 3f && new Vector2(d.x, d.z).magnitude < TriggerRadius)
                    {
                        b.Reached = true;
                        b.ReachedAt = ctx.SessionTime;
                        Debug.Log($"[QAHarness] Planted bug triggered: {b.Name}");
                        b.Start();
                    }
                }
                else if (!b.Undone && b.Undo != null && ctx.SessionTime - b.ReachedAt > b.UndoAfter)
                {
                    b.Undone = true;
                    b.Undo();
                }
            }
        }

        // Match every report to a planted bug by detector and time. Anything left over needs a human check.
        public void Score(HarnessContext ctx)
        {
            var unmatched = new List<BugReport>(ctx.Bugs);
            foreach (var b in bugs.Where(b => b.Reached))
            {
                var match = unmatched.FirstOrDefault(r => r.Detector == b.Detector
                    && r.Time >= b.ReachedAt - 0.1f && r.Time <= b.ReachedAt + b.ReportWindow);
                if (match == null) continue;
                b.Caught = true;
                unmatched.Remove(match);
            }
            OtherReports = unmatched.Count;
        }

        // For example: Missing floor=caught,Freeze=missed
        public string TypeResults =>
            string.Join(",", bugs.Where(b => b.Reached).Select(b => b.Name + "=" + (b.Caught ? "caught" : "missed")));

        public IEnumerable<string> TableRows() =>
            bugs.Select(b => $"| {b.Name} | {(b.Reached ? $"yes, {b.ReachedAt:0}s" : "no")} | {(b.Caught ? "yes" : b.Reached ? "MISSED" : "-")} |");

        // ---------- The bugs ----------

        void RemoveFloor()
        {
            if (!Physics.Raycast(adapter.Player.position + Vector3.up * 0.5f, Vector3.down, out var hit, 4f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return;
            floor = hit.collider;
            floor.enabled = false;
        }

        void RestoreFloor()
        {
            if (floor != null) floor.enabled = true;
            floor = null;
        }

        void BuildTrap()
        {
            Vector3 center = adapter.Player.position + Vector3.up * 2f;
            foreach (var side in new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right })
            {
                var wall = new GameObject("Planted invisible wall");
                wall.transform.position = center + side * 0.75f;
                wall.AddComponent<BoxCollider>().size = side.x != 0f ? new Vector3(0.2f, 8f, 1.8f) : new Vector3(1.8f, 8f, 0.2f);
                walls.Add(wall);
            }
        }

        void RemoveTrap()
        {
            foreach (var w in walls) if (w != null) UnityEngine.Object.Destroy(w);
            walls.Clear();
        }

        public void Dispose()
        {
            RestoreFloor();
            RemoveTrap();
            adapter.BreakHealth(false);
        }
    }
}
