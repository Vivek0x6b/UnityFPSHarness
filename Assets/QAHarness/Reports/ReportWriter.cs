using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace QAHarness
{
    // Writes one Jira-style Markdown report per bug, a screenshot, and a session summary.
    public class ReportWriter
    {
        public string SessionDir { get; }
        readonly string game;
        readonly string agent;
        readonly int seed;
        int count;

        public ReportWriter(string game, string agent, int seed)
        {
            this.game = game;
            this.agent = agent;
            this.seed = seed;
            string root = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "QAReports");
            SessionDir = Path.Combine(root, DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss"));
            Directory.CreateDirectory(SessionDir);
        }

        static string Build => $"Unity {Application.unityVersion}, app version {Application.version}";
        static string Fmt(Vector3 v) => $"({v.x:0.00}, {v.y:0.00}, {v.z:0.00})";

        public void WriteBug(BugReport b)
        {
            count++;
            b.Id = $"BUG-{count:000}";
            b.ScreenshotFile = b.Id + ".png";
            ScreenCapture.CaptureScreenshot(Path.Combine(SessionDir, b.ScreenshotFile));

            var sb = new StringBuilder();
            sb.AppendLine($"# {b.Id}: {b.Title}");
            sb.AppendLine();
            sb.AppendLine("| Field | Value |");
            sb.AppendLine("|---|---|");
            sb.AppendLine($"| Severity | {b.Severity} |");
            sb.AppendLine($"| Category | {b.Category} |");
            sb.AppendLine($"| Found by | {b.Detector} |");
            sb.AppendLine($"| Game | {game} |");
            sb.AppendLine($"| Scene | {UnityEngine.SceneManagement.SceneManager.GetActiveScene().name} |");
            sb.AppendLine($"| Build | {Build} |");
            sb.AppendLine($"| Agent / seed | {agent} / {seed} |");
            sb.AppendLine($"| Time in session | {b.Time:0.0} s |");
            sb.AppendLine($"| Player position | {Fmt(b.Position)} |");
            sb.AppendLine();
            sb.AppendLine("## Steps to reproduce");
            sb.AppendLine($"1. Open the project and load scene **{UnityEngine.SceneManagement.SceneManager.GetActiveScene().name}**.");
            sb.AppendLine($"2. Run the **{agent}** session from the **QA Harness** menu with seed **{seed}**.");
            sb.AppendLine($"3. Wait about {b.Time:0} s. If it does not repeat, move the player to {Fmt(b.Position)} and use the inputs below.");
            sb.AppendLine("4. Observe the result below.");
            sb.AppendLine();
            sb.AppendLine("## Expected result");
            sb.AppendLine(b.Expected);
            sb.AppendLine();
            sb.AppendLine("## Actual result");
            sb.AppendLine(b.Actual);
            sb.AppendLine();
            if (!string.IsNullOrEmpty(b.ExtraDetails))
            {
                sb.AppendLine("## Stack trace");
                sb.AppendLine("```");
                sb.AppendLine(b.ExtraDetails.Trim());
                sb.AppendLine("```");
                sb.AppendLine();
            }
            sb.AppendLine("## Last agent inputs");
            sb.AppendLine("```");
            foreach (var line in b.RecentActions ?? Array.Empty<string>()) sb.AppendLine(line);
            sb.AppendLine("```");
            sb.AppendLine();
            sb.AppendLine("## Screenshot");
            sb.AppendLine($"![{b.Id}]({b.ScreenshotFile})");

            File.WriteAllText(Path.Combine(SessionDir, b.Id + ".md"), sb.ToString());
            Debug.LogWarning($"[QAHarness] {b.Id} [{b.Severity}] {b.Title} at {Fmt(b.Position)}");
        }

        public void WriteSummary(HarnessContext ctx, float distance)
        {
            var sb = new StringBuilder();
            sb.AppendLine("# QA Harness session summary");
            sb.AppendLine();
            sb.AppendLine("| Field | Value |");
            sb.AppendLine("|---|---|");
            sb.AppendLine($"| Game | {game} |");
            sb.AppendLine($"| Build | {Build} |");
            sb.AppendLine($"| Agent / seed | {agent} / {seed} |");
            sb.AppendLine($"| Duration | {ctx.SessionTime:0.0} s |");
            sb.AppendLine($"| Distance covered | {distance:0} m |");
            sb.AppendLine($"| Level covered | {ctx.Coverage.Percent:0}% ({ctx.Coverage.VisitedCount} of {ctx.Coverage.Spots.Count} spots{(ctx.Coverage.HitLimit ? ", map limit reached, not reliable" : "")}) |");
            sb.AppendLine($"| Ended because | {ctx.StopReason} |");
            sb.AppendLine($"| Issues found | {ctx.Bugs.Count} |");
            sb.AppendLine();
            sb.AppendLine("## Issues by severity");
            foreach (var sev in new[] { "Critical", "Major", "Minor", "Needs review" })
                sb.AppendLine($"- {sev}: {ctx.Bugs.Count(b => b.Severity == sev)}");
            sb.AppendLine();
            if (ctx.Bugs.Count > 0)
            {
                sb.AppendLine("## Issues");
                sb.AppendLine("| ID | Severity | Title | Time |");
                sb.AppendLine("|---|---|---|---|");
                foreach (var b in ctx.Bugs)
                    sb.AppendLine($"| [{b.Id}]({b.Id}.md) | {b.Severity} | {b.Title.Replace("|", "/")} | {b.Time:0.0} s |");
            }
            else
            {
                sb.AppendLine("No issues detected in this session.");
            }

            byte[] map = ctx.Coverage.DrawPng(ctx.Bugs.Select(b => b.Position));
            if (map != null)
            {
                File.WriteAllBytes(Path.Combine(SessionDir, "coverage.png"), map);
                sb.AppendLine();
                sb.AppendLine("## Coverage map");
                sb.AppendLine("Top-down view. Green = visited, grey = not visited, blue = path walked, red = bug report.");
                sb.AppendLine();
                sb.AppendLine("![Coverage map](coverage.png)");
            }

            if (ctx.Planted != null)
            {
                sb.AppendLine();
                sb.AppendLine("## Planted bugs");
                sb.AppendLine("The game was broken on purpose in this session to test the harness.");
                sb.AppendLine();
                sb.AppendLine("| Bug | Reached | Caught |");
                sb.AppendLine("|---|---|---|");
                foreach (var row in ctx.Planted.TableRows()) sb.AppendLine(row);
                sb.AppendLine($"\nOther reports to check by hand: {ctx.Planted.OtherReports}");
            }

            if (ctx.Agent is AiAgent ai)
            {
                sb.AppendLine();
                sb.AppendLine("## AI decisions");
                sb.AppendLine($"{ai.AiDecisions} by the AI, {ai.FallbackDecisions} by simple rules. {ai.Usage}.");
                if (ai.LastError != null) sb.AppendLine($"\nLast AI error: {ai.LastError}");
                sb.AppendLine();
                sb.AppendLine("| Time | Chosen by | Target | Action | Reason |");
                sb.AppendLine("|---|---|---|---|---|");
                foreach (var line in ai.Log) sb.AppendLine($"| {line} |");
            }

            File.WriteAllText(Path.Combine(SessionDir, "SUMMARY.md"), sb.ToString());
        }
    }
}
