namespace QAHarness
{
    // Health must always stay a real number between 0 and max.
    public class HealthDetector : IDetector
    {
        bool reported;
        public string Name => "HealthDetector";

        public void Begin(HarnessContext ctx) { }

        public void Tick(HarnessContext ctx)
        {
            if (reported) return;
            float h = ctx.Adapter.CurrentHealth;
            float max = ctx.Adapter.MaxHealth;
            if (float.IsNaN(h) || h < 0f || h > max + 0.01f)
            {
                reported = true;
                ctx.Report(new BugReport
                {
                    Title = "Player health out of valid range",
                    Severity = "Major",
                    Category = "Gameplay logic",
                    Detector = Name,
                    Expected = $"Health between 0 and {max}.",
                    Actual = $"Health = {h}."
                });
            }
        }

        public void End(HarnessContext ctx) { }
    }
}
