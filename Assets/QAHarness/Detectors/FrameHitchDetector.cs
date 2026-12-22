using UnityEngine;

namespace QAHarness
{
    // Flags single frames that take far too long (visible freeze for the player).
    public class FrameHitchDetector : IDetector
    {
        public float HitchSeconds = 0.25f;
        public float IgnoreFirstSeconds = 5f;
        public float CooldownSeconds = 30f;
        float lastReportTime = -999f;
        float lastRealTime;
        int lastBugCount;
        int ignoreFrames;

        public string Name => "FrameHitchDetector";

        public void Begin(HarnessContext ctx) => lastRealTime = Time.realtimeSinceStartup;

        public void Tick(HarnessContext ctx)
        {
            // Real clock, because the harness runs the game on a fixed time step.
            float dt = Time.realtimeSinceStartup - lastRealTime;
            lastRealTime = Time.realtimeSinceStartup;

            // Saving a report and screenshot is slow. Don't blame the game for it.
            if (ctx.Bugs.Count != lastBugCount)
            {
                lastBugCount = ctx.Bugs.Count;
                ignoreFrames = 15;   // the screenshot is saved over the next few frames
            }
            if (ignoreFrames > 0)
            {
                ignoreFrames--;
                return;
            }

            if (ctx.SessionTime < IgnoreFirstSeconds || dt < HitchSeconds) return;
            if (ctx.SessionTime - lastReportTime < CooldownSeconds) return;

            lastReportTime = ctx.SessionTime;
            ctx.Report(new BugReport
            {
                Title = $"Frame hitch of {dt * 1000f:0} ms",
                Severity = "Minor",
                Category = "Performance",
                Detector = Name,
                Expected = $"Frame time under {HitchSeconds * 1000f:0} ms.",
                Actual = $"One frame took {dt * 1000f:0} ms. Measured in the Editor, confirm in a build."
            });
        }

        public void End(HarnessContext ctx) { }
    }
}
