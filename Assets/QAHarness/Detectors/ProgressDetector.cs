using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace QAHarness
{
    // Asks the most important question about a level: can the player still finish it?
    public class ProgressDetector : IDetector
    {
        const float DeadTooLong = 3f;
        const float NoEndTooLong = 8f;

        readonly Dictionary<string, float> deadSince = new Dictionary<string, float>();
        bool sawEnemies;
        float emptySince = -1f;
        bool reportedDead;
        bool reportedEnd;

        public string Name => "ProgressDetector";

        public void Begin(HarnessContext ctx) { }
        public void End(HarnessContext ctx) { }

        public void Tick(HarnessContext ctx)
        {
            int count = 0;
            foreach (var enemy in ctx.Adapter.GetEnemies())
            {
                count++;
                if (enemy.Health > 0f) { deadSince.Remove(enemy.Name); continue; }
                if (!deadSince.ContainsKey(enemy.Name)) deadSince[enemy.Name] = ctx.SessionTime;
                if (reportedDead || ctx.SessionTime - deadSince[enemy.Name] < DeadTooLong) continue;

                reportedDead = true;
                ctx.Report(new BugReport
                {
                    Title = "Enemy can't die, so the level can't be finished",
                    Severity = "Critical",
                    Category = "Game progress",
                    Detector = Name,
                    Expected = "An enemy with no health dies and is removed. When all enemies are gone, the level ends.",
                    Actual = $"An enemy had 0 health for more than {DeadTooLong:0} seconds and was still in the level.",
                    ExtraDetails = $"{enemy.Name} at {enemy.Position}"
                });
            }

            if (count > 0) { sawEnemies = true; emptySince = -1f; return; }
            if (!sawEnemies || ctx.Adapter.IsGameOver) return;
            if (emptySince < 0f) emptySince = ctx.SessionTime;
            if (reportedEnd || ctx.SessionTime - emptySince < NoEndTooLong) return;

            reportedEnd = true;
            ctx.Report(new BugReport
            {
                Title = "All enemies are gone but the level does not end",
                Severity = "Critical",
                Category = "Game progress",
                Detector = Name,
                Expected = "The level ends after the last enemy.",
                Actual = $"There were no enemies left for {NoEndTooLong:0} seconds and the game went on."
            });
        }
    }
}
