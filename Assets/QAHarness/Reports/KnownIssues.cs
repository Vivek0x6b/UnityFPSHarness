using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace QAHarness
{
    // Bugs the team already knows about, one per line in QAKnownIssues.txt next to the Assets folder.
    // A run only fails when it finds something that is not on this list.
    public class KnownIssues
    {
        const float SamePlace = 8f;

        class Issue { public string Detector, Title; public float X, Y, Z; public bool Anywhere; }

        readonly List<Issue> issues = new List<Issue>();
        readonly string file;

        public KnownIssues(string projectFolder)
        {
            file = Path.Combine(projectFolder, "QAKnownIssues.txt");
            if (!File.Exists(file)) return;
            foreach (var line in File.ReadAllLines(file))
            {
                var c = line.Split('|').Select(s => s.Trim()).ToArray();
                if (line.StartsWith("#") || c.Length < 3) continue;
                var issue = new Issue { Detector = c[0], Title = c[1], Anywhere = c[2] == "anywhere" };
                if (!issue.Anywhere)
                {
                    var p = c[2].Split(' ').Select(v => float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out float f) ? f : float.NaN).ToArray();
                    if (p.Length != 3 || p.Any(float.IsNaN)) continue;
                    issue.X = p[0]; issue.Y = p[1]; issue.Z = p[2];
                }
                issues.Add(issue);
            }
        }

        // Numbers in a title can change from run to run, for example "12 of 12 characters".
        public static string Plain(string title) => new string(title.Where(ch => !char.IsDigit(ch)).ToArray());

        static bool Same(Issue i, BugEntry b)
        {
            if (i.Detector != b.detector || Plain(i.Title) != Plain(b.title)) return false;
            float dx = i.X - b.x, dy = i.Y - b.y, dz = i.Z - b.z;
            return i.Anywhere || Math.Sqrt(dx * dx + dy * dy + dz * dz) < SamePlace;
        }

        public void Compare(ReportData data)
        {
            foreach (var b in data.bugs) b.known = issues.Any(i => Same(i, b));
            data.knownNotSeen = issues.Where(i => !data.bugs.Any(b => Same(i, b))).Select(i => i.Title).Distinct().ToList();

            // A new bug fails the run. A new one that could not be repeated needs a person to look at it.
            var fresh = data.bugs.Where(b => !b.known).ToList();
            bool sure = fresh.Any(b => b.severity != "Needs review" && (b.tries == 0 || b.reproduced > 0));
            data.verdict = fresh.Count == 0 ? "PASS" : sure ? "FAIL" : "CHECK";
        }

        public int Add(IEnumerable<BugEntry> bugs)
        {
            var lines = new List<string>();
            if (!File.Exists(file)) lines.Add("# Known bugs: detector | title | place. A run fails only when it finds something that is not here.");
            int added = 0;
            foreach (var b in bugs)
            {
                if (issues.Any(i => Same(i, b))) continue;
                bool anywhere = b.severity == "Minor";   // small movement problems are the same in every place
                string place = anywhere ? "anywhere" : string.Format(CultureInfo.InvariantCulture, "{0:0.0} {1:0.0} {2:0.0}", b.x, b.y, b.z);
                lines.Add($"{b.detector} | {b.title.Replace("|", "/")} | {place}");
                issues.Add(new Issue { Detector = b.detector, Title = b.title, X = b.x, Y = b.y, Z = b.z, Anywhere = anywhere });
                added++;
            }
            if (added > 0) File.AppendAllLines(file, lines);
            return added;
        }
    }
}
