using System.Collections.Generic;
using UnityEngine;

namespace QAHarness
{
    // A bug detector watches the game every frame and reports problems.
    public interface IDetector
    {
        string Name { get; }
        void Begin(HarnessContext ctx);
        void Tick(HarnessContext ctx);
        void End(HarnessContext ctx);
    }

    // Shared state for one test session.
    public class HarnessContext
    {
        public IGameAdapter Adapter;
        public IAgent Agent;
        public int Seed;
        public CoverageMap Coverage;
        public PlantedBugs Planted;   // null in normal sessions
        public float SessionTime;
        public Vector3 SpawnPosition;
        public AgentAction CurrentAction;
        public string StopReason { get; private set; }
        public readonly List<BugReport> Bugs = new List<BugReport>();

        // While a bug is being repeated, reports go here and are not counted as new bugs.
        public List<BugReport> RepeatReports;

        const int ReplayFrames = 480;        // 8 seconds
        const int ExtraFrames = 45;          // keep recording a little after the bug
        readonly Queue<ReplayFrame> lastFrames = new Queue<ReplayFrame>();
        BugReport recording;
        int recordingLeft;

        internal System.Action<BugReport> OnReport;
        readonly Queue<string> recentActions = new Queue<string>();
        string lastActionText;

        public void Report(BugReport bug)
        {
            bug.Time = SessionTime;
            bug.Position = Adapter.Player != null ? Adapter.Player.position : Vector3.zero;
            if (RepeatReports != null) { RepeatReports.Add(bug); return; }
            bug.Replay.AddRange(lastFrames);
            bug.ReplayBugFrame = bug.Replay.Count;
            recording = bug;
            recordingLeft = ExtraFrames;
            bug.RecentActions = recentActions.ToArray();
            Bugs.Add(bug);
            OnReport?.Invoke(bug);
        }

        public void RecordFrame(ReplayFrame frame)
        {
            lastFrames.Enqueue(frame);
            if (lastFrames.Count > ReplayFrames) lastFrames.Dequeue();
            if (recording == null) return;
            recording.Replay.Add(frame);
            if (--recordingLeft <= 0) recording = null;
        }

        public void RequestStop(string reason)
        {
            if (StopReason == null) StopReason = reason;
        }

        public void RecordAction(AgentAction a)
        {
            // Only log when the keys change. The mouse changes every frame and would push out everything useful.
            string text = a.KeysText;
            if (text == lastActionText) return;
            lastActionText = text;
            recentActions.Enqueue($"{SessionTime,6:0.0}s  {text}");
            while (recentActions.Count > 8) recentActions.Dequeue();
        }
    }
}
