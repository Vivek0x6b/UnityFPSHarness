using System;
using System.Collections.Generic;

namespace QAHarness
{
    // Everything about one session in a plain form. Saved as result.json and used to build the report page.
    [Serializable]
    public class ReportData
    {
        public string game, scene, build, agent, date, endReason, verdict, coverageImage;
        public int seed, spots, visited;
        public float seconds, distance, coverage;
        public List<BugEntry> bugs = new List<BugEntry>();
        public List<TestEntry> tests = new List<TestEntry>();
        public List<string> knownNotSeen = new List<string>();
    }

    [Serializable]
    public class BugEntry
    {
        public string id, title, severity, category, detector, expected, actual, details, screenshot;
        public float time, x, y, z;
        public bool known;
        public int tries, reproduced;
    }

    [Serializable]
    public class TestEntry
    {
        public string name, test;
        public float time, hang;
        public bool reached;
        public int reports;
    }
}
