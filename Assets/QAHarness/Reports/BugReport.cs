using System.Collections.Generic;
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
        public List<ReplayFrame> Replay = new List<ReplayFrame>();   // the last seconds before the bug, to repeat it
        public int ReplayBugFrame;   // where in Replay the bug was reported
        public int Tries;
        public int Reproduced;
    }

    public struct ReplayFrame
    {
        public Vector3 Feet;
        public float Yaw;
        public float Pitch;
        public bool OnFloor;
        public AgentAction Action;
    }
}
