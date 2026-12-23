using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace QAHarness
{
    // One place in the code where the AI expects a bug, and what happened when the bot tested it.
    [Serializable]
    public class CodeIdea
    {
        public string file, line, guess, symptom, test;
        public List<int> lines = new List<int>();   // where that line of code is in the file
        public bool tested, seen, inError;
        public string seenIn;
        public string bugId, bugTitle, bugActual, screenshot, page;
    }

    [Serializable]
    public class CodeReviewData
    {
        public string game, model, date;
        public int filesRead, linesRead, inputTokens, outputTokens, rejected;
        public List<CodeIdea> ideas = new List<CodeIdea>();
    }

    // The part of the code review that doesn't need Unity: choosing files, checking the AI's answer,
    // comparing guesses with bug reports and writing the page.
    public static class CodeReview
    {
        public const string Movement = "movement", Playthrough = "playthrough", Reload = "script_reload";
        public static readonly string[] Tests = { Movement, Playthrough, Reload };

        // What the harness can recognize by itself, and which report proves it.
        static readonly Dictionary<string, (string detector, string words)[]> Symptoms = new Dictionary<string, (string, string)[]>
        {
            ["jump_in_air"] = new[] { ("MovementDetector", "jump again"), ("MovementDetector", "stays in the air") },
            ["hangs_in_air"] = new[] { ("MovementDetector", "hangs"), ("MovementDetector", "stays in the air") },
            ["player_stuck"] = new[] { ("StuckDetector", "") },
            ["falls_out_of_level"] = new[] { ("FallThroughDetector", "") },
            ["enemy_cannot_die"] = new[] { ("ProgressDetector", "can't die") },
            ["level_does_not_end"] = new[] { ("ProgressDetector", "") },
            ["enemies_cannot_walk"] = new[] { ("NavMeshDetector", "") },
            ["script_error"] = new[] { ("ConsoleErrorDetector", "") },
            ["health_out_of_range"] = new[] { ("HealthDetector", "") }
        };

        // One broad question gives shallow answers, so the AI reads the code three times with a different job each time.
        public static readonly string[] Jobs =
        {
            "Your job is player movement. Work through walking, jumping, falling, crouching and the ground check with the real numbers from the settings. " +
            "What happens next to a wall, against the side of a box, under a low ceiling, on an edge, or on top of a character?",

            "Your job is the life of objects and events. List every event or message that a script starts listening to, and check in every script that it stops listening when the object is destroyed. " +
            "Compare scripts that do the same thing and look for the one that does it differently. Think about what static data still holds after the game is stopped and started again, or after a script reload.",

            "Your job is combat and finishing the level. Follow everything that happens from the last hit on an enemy until the level ends. " +
            "What if one step throws an error, runs twice, or runs in another order? Can an enemy, a counter or an objective end up in a state that never completes?"
        };

        public const string Prompt =
            "You are a senior game tester who can read C#. You get scripts from a Unity first-person shooter and some settings. " +
            "The project compiles and the game normally works, so don't report missing references or values that are not set. References are left out of the settings on purpose. " +
            "Find places where the code itself makes a bug likely, and pick guesses that a bot can check by playing. " +
            "The bot has three tests. " +
            "movement: jumps again and again while pushing against the sides of objects and walls, does single jumps under low ceilings, and crouches quickly. " +
            "playthrough: fights and kills every enemy to finish the level. " +
            "script_reload: Unity reloads all scripts while the game is running in the editor, then the game is stopped, started again and played to the end. " +
            "The bot can only notice these symptoms: jump_in_air, hangs_in_air, player_stuck, falls_out_of_level, enemy_cannot_die, level_does_not_end, enemies_cannot_walk, script_error, health_out_of_range. " +
            "Read every script completely before you answer. Give your 3 to 5 best guesses, the most likely first. The bot tests them, so a guess may be wrong, but each one needs a real reason in the code. " +
            "Copy one full line of code exactly, so a person can find it. In guess, say in one or two short plain sentences what is wrong and what the player would see. " +
            "Reply with only a JSON object: {\"ideas\":[{\"file\":\"Name.cs\",\"line\":\"exact line of code\",\"guess\":\"...\",\"symptom\":\"one from the list\",\"test\":\"one of the three tests\"}]} ";

        static readonly (string word, int points)[] Interesting =
        {
            ("CharacterController", 6), ("Jump", 4), ("isGrounded", 4), ("IsGrounded", 4), ("CheckSphere", 4), ("CollisionFlags", 4),
            ("Crouch", 2), ("TakeDamage", 4), ("OnDie", 4), ("OnDeath", 4), ("CurrentHealth", 3), ("AddListener", 5), ("RemoveListener", 5),
            ("OnDestroy", 3), ("static event", 4), ("static ", 1), ("Broadcast", 4), ("Objective", 3), ("EndGame", 3), ("Win", 1),
            ("NavMeshAgent", 2), ("Destroy(gameObject", 2), ("Unregister", 3)
        };

        public static int Score(string code) => Interesting.Sum(i => code.Contains(i.word) ? i.points : 0);

        // The AI sometimes remembers a line that isn't there. Those guesses are thrown away.
        public static bool IsReal(CodeIdea idea, IDictionary<string, string> files, out string reason)
        {
            reason = null;
            string name = (idea.file ?? "").Replace('\\', '/').Split('/').Last();
            if (!files.TryGetValue(name, out string code)) reason = "unknown file";
            else if (Squeeze(idea.line).Length < 8 || !Squeeze(code).Contains(Squeeze(idea.line))) reason = "line not in the file";
            else if (!Symptoms.ContainsKey(idea.symptom ?? "")) reason = "unknown symptom";
            else if (!Tests.Contains(idea.test)) reason = "unknown test";
            idea.file = name;
            return reason == null;
        }

        public static List<int> FindLines(CodeIdea idea, string code)
        {
            var rows = code.Split('\n');
            string wanted = Squeeze(idea.line);
            return Enumerable.Range(1, rows.Length).Where(n => Squeeze(rows[n - 1]).Contains(wanted) || (Squeeze(rows[n - 1]).Length > 7 && wanted.Contains(Squeeze(rows[n - 1])))).ToList();
        }

        public static void Forget(CodeReviewData review)
        {
            foreach (var i in review.ideas) { i.tested = i.seen = i.inError = false; i.bugId = i.bugTitle = i.bugActual = i.screenshot = i.page = i.seenIn = ""; }
        }

        // True if an error in the game went through this exact line. Unity writes it like "Name.cs:32".
        static bool IsInError(CodeIdea idea, ReportData result) =>
            result.bugs.Where(b => b.detector == "ConsoleErrorDetector").Any(b => idea.lines.Any(n =>
                System.Text.RegularExpressions.Regex.IsMatch(b.details ?? "", $@"[/\\]{System.Text.RegularExpressions.Regex.Escape(idea.file)}:{n}\)")));

        public static bool Same(CodeIdea a, CodeIdea b) => a.file == b.file && Squeeze(a.line) == Squeeze(b.line) && a.symptom == b.symptom;

        // Leaves only the plain values, because links to other objects are just numbers that mean nothing to the AI.
        public static string PlainValues(string json) =>
            System.Text.RegularExpressions.Regex.Replace(json, "\"[^\"]+\":\\{\"(instanceID|fileID|entityId)\":[^}]*\\},?", "").Replace(",}", "}");

        static string Squeeze(string s) => new string((s ?? "").Where(c => !char.IsWhiteSpace(c)).ToArray());

        public static void Compare(CodeReviewData review, string test, ReportData result, string folder)
        {
            bool errors = result.bugs.Any(b => b.detector == "ConsoleErrorDetector");
            foreach (var idea in review.ideas)
            {
                if (idea.test == test) idea.tested = true;
                if (idea.seen) continue;
                var proof = Symptoms[idea.symptom];
                var bug = result.bugs.FirstOrDefault(b => proof.Any(p => p.detector == b.detector && b.title.Contains(p.words)));
                if (bug == null) continue;

                // When the game wrote an error, it says which lines were involved. Then a guess about another line
                // gets no credit, even if the player saw the same problem.
                bool needsError = idea.symptom == "script_error" || (bug.detector == "ProgressDetector" && errors);
                idea.inError = IsInError(idea, result);
                if (needsError && !idea.inError) continue;

                idea.tested = idea.seen = true;
                idea.seenIn = test;
                idea.bugId = bug.id;
                idea.bugTitle = bug.title;
                idea.bugActual = bug.actual;
                idea.screenshot = $"../{folder}/{bug.screenshot}";
                idea.page = $"../{folder}/report.html";
            }
        }

        public static string Page(CodeReviewData d)
        {
            Func<string, string> e = HtmlReport.E;
            int seen = d.ideas.Count(i => i.seen), tested = d.ideas.Count(i => i.tested);
            var sb = new StringBuilder();
            sb.Append("<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">");
            sb.Append($"<title>AI code review: {e(d.game)}</title><style>{HtmlReport.Css}");
            sb.Append("pre{margin:0 0 12px;padding:10px 12px;background:var(--bg);border:1px solid var(--line);border-radius:4px;overflow-x:auto;font:14px/1.5 Consolas,monospace}");
            sb.Append(".seen{color:var(--green);border-color:currentColor;font-weight:600}.single{grid-template-columns:1fr}a{color:var(--blue)}</style></head><body><main>");
            sb.Append($"<div class=\"top\"><div class=\"verdict {(seen > 0 ? "PASS" : "CHECK")}\">{seen} of {tested}</div><div><h1>{e(d.game)}</h1>");
            sb.Append($"<p>The AI read the code and guessed where the bugs are. The bot then played the game to check, and saw {seen} of the {tested} guesses happen.</p>");
            sb.Append($"<p class=\"soft\">{e(d.model)}, {e(d.date)}</p></div></div><dl class=\"facts\">");
            HtmlReport.Fact(sb, "Scripts read", d.filesRead.ToString());
            HtmlReport.Fact(sb, "Lines of code", d.linesRead.ToString());
            HtmlReport.Fact(sb, "Guesses", d.ideas.Count.ToString());
            HtmlReport.Fact(sb, "Thrown away", d.rejected.ToString());
            HtmlReport.Fact(sb, "AI tokens", (d.inputTokens + d.outputTokens).ToString());
            sb.Append("</dl>");

            foreach (var group in d.ideas.GroupBy(i => i.seen ? 0 : i.tested ? 1 : 2).OrderBy(g => g.Key))
            {
                sb.Append(group.Key == 0 ? "<h2>Seen in the game</h2><p>The bot saw what the AI expected. A person still has to confirm that this line is the cause.</p>"
                        : group.Key == 1 ? "<h2>Not seen</h2><p>The guess may be wrong, or the bot did not get into the right situation.</p>"
                        : "<h2>Not tested</h2><p>The test for these did not finish.</p>");
                foreach (var i in group)
                {
                    sb.Append($"<article class=\"bug{(i.seen ? "" : " single")}\">");
                    if (i.seen) sb.Append($"<img src=\"{e(i.screenshot)}\" alt=\"Screenshot of {e(i.bugTitle)}\" loading=\"lazy\">");
                    string state = i.seen ? "<span class=\"tag seen\">Seen in the game</span>" : i.tested ? "<span class=\"tag\">Not seen</span>" : "<span class=\"tag\">Not tested</span>";
                    sb.Append($"<div><div class=\"tags\">{state}<span class=\"tag\">{e(i.file)}</span></div><h3>{e(i.guess)}</h3><pre>{e(i.line.Trim())}</pre><dl>");
                    HtmlReport.Row(sb, "Test", e((i.seen ? i.seenIn : i.test).Replace('_', ' ')));
                    if (i.seen)
                    {
                        HtmlReport.Row(sb, "Result", e(i.bugActual));
                        if (i.inError) HtmlReport.Row(sb, "Proof", "The error in the game went through this exact line.");
                        HtmlReport.Row(sb, "Report", $"<a href=\"{e(i.page)}\">{e(i.bugId)}: {e(i.bugTitle)}</a>");
                    }
                    sb.Append("</dl></div></article>");
                }
            }
            sb.Append("</main></body></html>");
            return sb.ToString();
        }
    }
}
