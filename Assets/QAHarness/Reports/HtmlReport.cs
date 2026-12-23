using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace QAHarness
{
    // Turns one session into a single web page. No internet needed, the pictures are in the same folder.
    public static class HtmlReport
    {
        internal const string Css = @"
:root{--bg:#f4f5f3;--card:#fff;--ink:#1c2420;--soft:#5d6963;--line:#dce1dd;--red:#b3261e;--amber:#8a5a00;--green:#1f6b43;--blue:#2b5f8a}
@media(prefers-color-scheme:dark){:root{--bg:#121614;--card:#1b211e;--ink:#e8ece9;--soft:#9aa7a0;--line:#2e3733;--red:#ff8a80;--amber:#f0b84d;--green:#7ed3a2;--blue:#8fc1ea}}
*{box-sizing:border-box}
body{margin:0;background:var(--bg);color:var(--ink);font:16px/1.55 'Segoe UI',system-ui,sans-serif}
main{max-width:1040px;margin:0 auto;padding:40px 20px 80px}
h1{font-size:30px;line-height:1.2;margin:0 0 6px}
h2{font-size:20px;margin:48px 0 14px}
h3{font-size:18px;line-height:1.35;margin:0 0 10px}
p{margin:0 0 10px;max-width:70ch}
.soft{color:var(--soft)}
.top{display:flex;gap:28px;align-items:center;flex-wrap:wrap;border-bottom:1px solid var(--line);padding-bottom:28px}
.verdict{font-size:34px;font-weight:700;padding:14px 26px;border:3px solid;border-radius:6px}
.PASS{color:var(--green)}.FAIL{color:var(--red)}.CHECK{color:var(--amber)}
.facts{display:grid;grid-template-columns:repeat(auto-fit,minmax(150px,1fr));gap:18px;margin:26px 0 0}
.facts dt{color:var(--soft);font-size:14px}.facts dd{margin:0;font-size:22px;font-weight:600}
.bug{background:var(--card);border:1px solid var(--line);border-radius:6px;display:grid;grid-template-columns:minmax(0,5fr) minmax(0,6fr);margin:0 0 20px;overflow:hidden}
.bug img{width:100%;height:100%;object-fit:cover;object-position:left;display:block;min-height:220px;background:#333}
.bug>div{padding:20px 22px}
.tags{display:flex;flex-wrap:wrap;gap:8px;margin:0 0 12px;font-size:14px}
.tag{border:1px solid var(--line);border-radius:4px;padding:1px 8px}
.Critical,.Major{color:var(--red);border-color:currentColor}.Minor{color:var(--amber);border-color:currentColor}.new{color:var(--blue);border-color:currentColor;font-weight:600}
.bug dl{margin:0;display:grid;grid-template-columns:auto 1fr;gap:4px 14px}
.bug dt{color:var(--soft)}.bug dd{margin:0;overflow-wrap:anywhere}
.tries{display:inline-flex;gap:4px;margin-right:8px;vertical-align:-1px}
.tries i{width:14px;height:14px;border-radius:3px;border:2px solid var(--soft)}.tries i.hit{background:var(--green);border-color:var(--green)}
.bar{display:grid;grid-template-columns:minmax(110px,190px) 1fr 62px;gap:12px;align-items:center;margin:5px 0;font-size:15px}
.bar b{display:block;height:14px;border-radius:2px;background:var(--soft);min-width:2px}.bar.bad b{background:var(--red)}
.bar span:last-child{text-align:right;font-variant-numeric:tabular-nums}
.map{max-width:560px;width:100%;border-radius:6px;display:block}
@media(max-width:760px){.bug{grid-template-columns:1fr}.verdict{font-size:26px}}";

        internal static string E(string s) => (s ?? "").Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
        static string N(float v, string format = "0.0") => v.ToString(format, CultureInfo.InvariantCulture);
        static string Clock(float s) => $"{(int)s / 60}:{(int)s % 60:00}";

        public static string Build(ReportData d)
        {
            var sb = new StringBuilder();
            sb.Append("<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">");
            sb.Append($"<title>{E(d.verdict)}: {E(d.game)}</title><style>{Css}</style></head><body><main>");

            int fresh = d.bugs.Count(b => !b.known);
            sb.Append("<div class=\"top\">");
            sb.Append($"<div class=\"verdict {E(d.verdict)}\">{E(d.verdict)}</div><div><h1>{E(d.game)}</h1>");
            sb.Append($"<p>{E(Headline(d, fresh))}</p><p class=\"soft\">{E(d.scene)}, {E(d.agent)}, {E(d.build)}, {E(d.date)}</p></div></div>");

            sb.Append("<dl class=\"facts\">");
            Fact(sb, "Played for", Clock(d.seconds));
            Fact(sb, "Walked", N(d.distance, "0") + " m");
            if (d.spots > 0) Fact(sb, "Level covered", N(d.coverage, "0") + "%");
            Fact(sb, "New bugs", fresh.ToString());
            Fact(sb, "Known bugs", (d.bugs.Count - fresh).ToString());
            sb.Append("</dl>");

            if (d.bugs.Count > 0) sb.Append("<h2>Bugs</h2>");
            foreach (var b in d.bugs.OrderBy(b => b.known).ThenBy(b => Rank(b.severity))) Bug(sb, b);

            if (d.knownNotSeen.Count > 0)
            {
                sb.Append("<h2>Known bugs that did not show up</h2><p>They may be fixed, or this run did not go there.</p><ul>");
                foreach (var t in d.knownNotSeen) sb.Append($"<li>{E(t)}</li>");
                sb.Append("</ul>");
            }

            Tests(sb, d.tests);

            if (!string.IsNullOrEmpty(d.coverageImage))
            {
                sb.Append("<h2>Where the bot went</h2><p>Seen from above. Green was visited, grey was not. The blue line is the path and red marks a bug.</p>");
                sb.Append($"<img class=\"map\" src=\"{E(d.coverageImage)}\" alt=\"Map of the level with the path of the bot\">");
            }
            sb.Append("</main></body></html>");
            return sb.ToString();
        }

        static string Headline(ReportData d, int fresh)
        {
            if (d.bugs.Count == 0) return "No bugs found in this run.";
            if (d.verdict == "PASS") return "Nothing new. Every bug in this run was already known.";
            string count = fresh == 1 ? "1 new bug" : fresh + " new bugs";
            return d.verdict == "FAIL" ? $"The game has {count}." : $"{count} could not be repeated. A person should look.";
        }

        static int Rank(string severity) => Array.IndexOf(new[] { "Critical", "Major", "Minor" }, severity) is int i && i >= 0 ? i : 9;

        internal static void Fact(StringBuilder sb, string name, string value) => sb.Append($"<div><dt>{E(name)}</dt><dd>{E(value)}</dd></div>");

        static void Bug(StringBuilder sb, BugEntry b)
        {
            sb.Append($"<article class=\"bug\"><img src=\"{E(b.screenshot)}\" alt=\"Screenshot of {E(b.id)}\" loading=\"lazy\"><div>");
            sb.Append($"<div class=\"tags\"><span class=\"tag\">{E(b.id)}</span><span class=\"tag {E(b.severity.Split(' ')[0])}\">{E(b.severity)}</span>");
            sb.Append(b.known ? "<span class=\"tag\">Known</span>" : "<span class=\"tag new\">New</span>");
            sb.Append($"</div><h3>{E(b.title)}</h3><dl>");
            Row(sb, "Expected", E(b.expected));
            Row(sb, "Actual", E(b.actual));
            if (b.tries > 0)
            {
                string boxes = string.Concat(Enumerable.Range(0, b.tries).Select(i => i < b.reproduced ? "<i class=\"hit\"></i>" : "<i></i>"));
                Row(sb, "Repeated", $"<span class=\"tries\" aria-hidden=\"true\">{boxes}</span>{b.reproduced} of {b.tries} times");
            }
            Row(sb, "Where", $"{N(b.x)}, {N(b.y)}, {N(b.z)} at {Clock(b.time)}");
            if (!string.IsNullOrEmpty(b.details) && b.details.Length < 200) Row(sb, "Details", E(b.details));
            sb.Append("</dl></div></article>");
        }

        internal static void Row(StringBuilder sb, string name, string html) => sb.Append($"<dt>{E(name)}</dt><dd>{html}</dd>");

        // Same objects are grouped, so one bad crate stands out next to twenty normal walls.
        static void Tests(StringBuilder sb, List<TestEntry> tests)
        {
            var groups = tests.Where(t => t.reached).GroupBy(t => t.test == "jump against it" ? t.name : t.test)
                .Select(g => (name: g.Key, count: g.Count(), hang: g.Max(t => t.hang)))
                .OrderByDescending(g => g.hang).ToList();
            if (groups.Count == 0) return;

            float longest = Math.Max(1f, groups.Max(g => g.hang));
            sb.Append("<h2>Jump and crouch tests</h2><p>The longest time the player stayed in the air with nothing underneath. At the top of a normal jump this is close to zero.</p>");
            foreach (var g in groups)
            {
                string label = g.count > 1 ? $"{g.name} (x{g.count})" : g.name;
                sb.Append($"<div class=\"bar{(g.hang >= 1f ? " bad" : "")}\"><span>{E(label)}</span><span><b style=\"width:{N(100f * g.hang / longest)}%\"></b></span><span>{N(g.hang)} s</span></div>");
            }
            int skipped = tests.Count(t => !t.reached);
            if (skipped > 0) sb.Append($"<p class=\"soft\">{skipped} more could not be reached.</p>");
        }
    }
}
