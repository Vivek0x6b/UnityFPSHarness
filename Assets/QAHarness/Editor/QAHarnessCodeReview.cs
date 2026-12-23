using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace QAHarness.EditorTools
{
    // The AI reads the game's own scripts and guesses where the bugs are. Then the bot plays the game to test every guess.
    // The scripts are sent to OpenAI, so only use this on code you are allowed to share.
    public static class QAHarnessCodeReview
    {
        const string FolderKey = "QAHarness.ReviewFolder", QueueKey = "QAHarness.ReviewQueue", StageKey = "QAHarness.ReviewStage";
        const string SkipKey = "QAHarness.ReviewSkip", RetryKey = "QAHarness.ReviewRetry", WaitingForStop = "waiting";
        const int MaxCharacters = 110000, MaxFileCharacters = 24000;

        static readonly string[] SkipFolders = { "/QAHarness/", "/Tests/", "/Editor/", "/Samples/", "/Plugins/", "/ThirdParty/", "/TextMesh Pro/", "/TutorialInfo/" };

        [Serializable] class Reply { public List<CodeIdea> ideas; }

        static OpenAiClient client;
        static Dictionary<string, string> files;
        static string code;
        static int job;
        static List<CodeIdea> guesses;

        public static bool Running => SessionState.GetString(StageKey, "") != "";

        [MenuItem("QA Harness/Run AI Code Review (reads the code, then tests its guesses, up to 20 min)", priority = 0)]
        static void Begin()
        {
            if (EditorApplication.isPlaying || client != null) { Debug.LogWarning("[QAHarness] Something is still running. Wait or stop it first."); return; }
            if (!OpenAiClient.HasKey) { Debug.LogError("[QAHarness] OPENAI_API_KEY not found. Set it, then restart Unity and Unity Hub."); return; }

            files = ReadScripts();
            if (files.Count == 0) { Debug.LogError("[QAHarness] No game scripts found."); return; }
            var text = new StringBuilder(SettingsText());
            foreach (var f in files) text.Append($"\n===== {f.Key} =====\n{f.Value}\n");
            code = text.ToString();
            job = 0;
            guesses = new List<CodeIdea>();

            client = new OpenAiClient();
            Ask();
            Debug.Log($"[QAHarness] The AI is reading {files.Count} scripts. This can take a few minutes.");
            EditorApplication.update += WaitForAi;
        }

        static void Ask()
        {
            Debug.Log($"[QAHarness] AI review, part {job + 1} of {CodeReview.Jobs.Length}.");
            client.Send(CodeReview.Prompt + CodeReview.Jobs[job], code, "high", 24000, 600);
        }

        static Dictionary<string, string> ReadScripts()
        {
            var found = new List<(string name, string code, int score)>();
            foreach (string path in Directory.GetFiles(Application.dataPath, "*.cs", SearchOption.AllDirectories))
            {
                string p = path.Replace('\\', '/');
                if (SkipFolders.Any(p.Contains)) continue;
                string code = File.ReadAllText(path);
                found.Add((Path.GetFileName(path), code, CodeReview.Score(code)));
            }

            var picked = new Dictionary<string, string>();
            int total = 0;
            foreach (var f in found.Where(f => f.score > 0).OrderByDescending(f => f.score))
            {
                if (f.code.Length > MaxFileCharacters || total + f.code.Length > MaxCharacters || picked.ContainsKey(f.name)) continue;
                total += f.code.Length;
                picked[f.name] = f.code;
            }
            return picked;
        }

        // Values set in the Inspector are not in the scripts, and they often decide if something is a bug.
        static string SettingsText()
        {
            var body = UnityEngine.Object.FindAnyObjectByType<CharacterController>();
            var sb = new StringBuilder("===== Settings =====\n");
            bool keepsStatics = EditorSettings.enterPlayModeOptionsEnabled && (EditorSettings.enterPlayModeOptions & EnterPlayModeOptions.DisableDomainReload) != 0;
            sb.Append(keepsStatics ? "Domain reload on Play is off, so static data is kept when the game is stopped and started again.\n"
                                   : "Domain reload on Play is on, so static data is reset every time the game starts.\n");
            if (body == null) return sb.ToString();
            sb.Append("The player object has these components and values:\n");
            foreach (var c in body.GetComponents<Component>())
            {
                if (c == null || sb.Length > 9000) continue;
                string json = CodeReview.PlainValues(EditorJsonUtility.ToJson(c));
                sb.Append($"{c.GetType().Name}: {(json.Length > 2500 ? json.Substring(0, 2500) : json)}\n");
            }
            return sb.ToString();
        }

        static void WaitForAi()
        {
            if (client == null) { EditorApplication.update -= WaitForAi; return; }
            if (!client.TryFinish(out string content, out string error)) return;

            if (error == null)
            {
                Reply reply = null;
                try { reply = JsonUtility.FromJson<Reply>(content); } catch { }
                if (reply == null || reply.ideas == null) error = "the answer could not be read";
                else guesses.AddRange(reply.ideas);
            }
            if (error != null) Debug.LogWarning($"[QAHarness] AI review, part {job + 1} failed: {error}");
            if (++job < CodeReview.Jobs.Length) { Ask(); return; }

            EditorApplication.update -= WaitForAi;
            var done = client;
            client = null;
            if (guesses.Count == 0) { Debug.LogError("[QAHarness] The AI review gave no guesses. See the warnings above."); return; }

            var review = new CodeReviewData
            {
                game = Application.productName, model = done.Model, date = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                filesRead = files.Count, linesRead = files.Values.Sum(c => c.Split('\n').Length),
                inputTokens = done.InputTokens, outputTokens = done.OutputTokens
            };
            foreach (var idea in guesses)
            {
                if (!CodeReview.IsReal(idea, files, out string reason)) { review.rejected++; Debug.Log($"[QAHarness] Guess thrown away ({reason}): {idea.guess}"); }
                else if (!review.ideas.Any(i => CodeReview.Same(i, idea)))
                {
                    idea.lines = CodeReview.FindLines(idea, files[idea.file]);
                    review.ideas.Add(idea);
                }
            }
            foreach (var idea in review.ideas) Debug.Log($"[QAHarness] AI guess in {idea.file}: {idea.guess} (test: {idea.test}, looking for: {idea.symptom})");

            string folder = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "QAReports", "review_" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss"));
            Directory.CreateDirectory(folder);
            SessionState.SetString(FolderKey, folder);
            Save(review);
            if (review.ideas.Count == 0) { Debug.LogWarning("[QAHarness] The AI had no guesses that can be tested."); return; }

            StartTests();
        }

        [MenuItem("QA Harness/Test the Last AI Guesses Again (free, up to 14 min)", priority = 1)]
        static void Again()
        {
            if (EditorApplication.isPlaying || client != null || Running) { Debug.LogWarning("[QAHarness] Something is still running. Wait or stop it first."); return; }
            string reports = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "QAReports");
            string last = Directory.Exists(reports) ? Directory.GetDirectories(reports, "review_*").Where(d => File.Exists(Path.Combine(d, "ideas.json"))).OrderBy(d => d).LastOrDefault() : null;
            if (last == null) { Debug.LogWarning("[QAHarness] No AI review found. Run one first."); return; }
            SessionState.SetString(FolderKey, last);
            var review = Load();
            CodeReview.Forget(review);
            files = ReadScripts();
            foreach (var idea in review.ideas)
                if (files.TryGetValue(idea.file, out string text)) idea.lines = CodeReview.FindLines(idea, text);
            Save(review);
            StartTests();
        }

        // Every test runs, because a guess can also show up in a test the AI did not expect.
        static void StartTests()
        {
            SessionState.SetString(QueueKey, string.Join(",", CodeReview.Tests));
            SessionState.SetInt(RetryKey, 0);
            if (!EditorApplication.isPlaying) { Next(); return; }

            // Somebody pressed Play while the AI was reading. Stop the game, and the first test starts after that.
            SessionState.SetString(StageKey, WaitingForStop);
            EditorApplication.isPlaying = false;
        }

        static string DataFile => Path.Combine(SessionState.GetString(FolderKey, ""), "ideas.json");
        static CodeReviewData Load() => JsonUtility.FromJson<CodeReviewData>(File.ReadAllText(DataFile));
        static void Save(CodeReviewData review) => File.WriteAllText(DataFile, JsonUtility.ToJson(review, true));

        static void Next()
        {
            var queue = SessionState.GetString(QueueKey, "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            if (queue.Length == 0) { ShowPage(); return; }
            SessionState.SetString(QueueKey, string.Join(",", queue.Skip(1)));
            SessionState.SetString(StageKey, queue[0]);
            SessionState.SetBool(SkipKey, queue[0] == CodeReview.Reload);
            Debug.Log($"[QAHarness] Testing the AI's guesses: {queue[0]}.");
            if (queue[0] == CodeReview.Movement) QAHarnessMenu.Run(1234, AgentKind.Movement, 300f);
            else if (queue[0] == CodeReview.Playthrough) QAHarnessMenu.Run(1234, AgentKind.Hunter, 180f);
            else QAHarnessReloadCheck.Begin();
        }

        // Called when a play session of the review has ended.
        public static void SessionEnded(string verdict, string page)
        {
            string stage = SessionState.GetString(StageKey, "");
            if (stage == WaitingForStop) { EditorApplication.delayCall += Next; return; }
            if (verdict == "")
            {
                // The script reload check plays twice, and the first time has no result.
                if (SessionState.GetBool(SkipKey, false)) { SessionState.SetBool(SkipKey, false); return; }
                if (SessionState.GetInt(RetryKey, 0) < 1)
                {
                    SessionState.SetInt(RetryKey, 1);
                    SessionState.SetString(QueueKey, stage + "," + SessionState.GetString(QueueKey, ""));
                    Debug.LogWarning($"[QAHarness] The {stage} test was stopped early. Trying it once more. Please don't touch Play.");
                    EditorApplication.delayCall += Next;
                    return;
                }
                Debug.LogError($"[QAHarness] The {stage} test did not finish.");
            }
            else
            {
                string folder = Path.GetDirectoryName(page);
                var review = Load();
                var result = JsonUtility.FromJson<ReportData>(File.ReadAllText(Path.Combine(folder, "result.json")));
                review.game = result.game;
                SessionState.SetInt(RetryKey, 0);
                CodeReview.Compare(review, stage, result, Path.GetFileName(folder));
                Save(review);
            }
            EditorApplication.delayCall += Next;
        }

        static void ShowPage()
        {
            SessionState.SetString(StageKey, "");
            var review = Load();
            string page = Path.Combine(SessionState.GetString(FolderKey, ""), "review.html");
            File.WriteAllText(page, CodeReview.Page(review));
            Debug.Log($"[QAHarness] AI code review done: {review.ideas.Count(i => i.seen)} of {review.ideas.Count} guesses seen in the game. {page}");
            Application.OpenURL("file:///" + page.Replace('\\', '/').Replace(" ", "%20"));
        }
    }
}
