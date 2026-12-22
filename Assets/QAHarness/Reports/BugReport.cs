using UnityEngine;

namespace QAHarness
{
    public class BugReport
    {
        public string Id;
        public string Title;
        public string Severity;      // Critical, Major, Minor, Needs review
        public string Category;
        public string Detector;
        public string Expected;
        public string Actual;
        public string ExtraDetails;
        public float Time;
        public Vector3 Position;
        public Vector3? Origin;      // where the problem started, if that is not where the player is now
        public string ScreenshotFile;
        public string[] RecentActions;
    }
}
