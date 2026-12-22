namespace QAHarness
{
    // Player drops far below the spawn height: fell through the floor or out of the level.
    public class FallThroughDetector : IDetector
    {
        public float MaxDropBelowSpawn = 25f;
        bool reported;

        public string Name => "FallThroughDetector";

        public void Begin(HarnessContext ctx) { }

        public void Tick(HarnessContext ctx)
        {
            if (reported) return;
            float y = ctx.Adapter.Player.position.y;
            if (y < ctx.SpawnPosition.y - MaxDropBelowSpawn)
            {
                reported = true;
                ctx.Report(new BugReport
                {
                    Title = "Player fell out of the playable area",
                    Severity = "Critical",
                    Category = "Collision / Level geometry",
                    Detector = Name,
                    Expected = "Player stays inside the level, or a kill zone catches the fall.",
                    Actual = $"Player Y = {y:0.0}, more than {MaxDropBelowSpawn}m below spawn ({ctx.SpawnPosition.y:0.0})."
                });
                ctx.RequestStop("Player out of bounds");
            }
        }

        public void End(HarnessContext ctx) { }
    }
}
