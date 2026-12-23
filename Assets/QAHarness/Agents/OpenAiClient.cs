using System;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace QAHarness
{
    // Minimal Chat Completions client. The key is read from the OPENAI_API_KEY environment variable
    // and is never logged or written to disk. OPENAI_MODEL and OPENAI_BASE_URL are optional overrides.
    public class OpenAiClient : IDisposable
    {
        [Serializable] class Message { public string role; public string content; }
        [Serializable] class Format { public string type; }
        [Serializable] class Request
        {
            public string model;
            public string reasoning_effort;
            public int max_completion_tokens;
            public Format response_format;
            public Message[] messages;
        }
        [Serializable] class Choice { public Message message; }
        [Serializable] class Usage { public int prompt_tokens; public int completion_tokens; }
        [Serializable] class Response { public Choice[] choices; public Usage usage; }

        static string Env(string name, string fallback)
        {
            string value = Environment.GetEnvironmentVariable(name);
            return string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
        }

        public static bool HasKey => Env("OPENAI_API_KEY", null) != null;
        public string Model { get; } = Env("OPENAI_MODEL", "gpt-6-luna");
        public int Requests { get; private set; }
        public int InputTokens { get; private set; }
        public int OutputTokens { get; private set; }

        UnityWebRequest request;
        public bool Busy => request != null;

        public void Send(string system, string user, string effort = "low", int maxTokens = 1500, int seconds = 20)
        {
            var body = new Request
            {
                model = Model,
                reasoning_effort = effort,
                max_completion_tokens = maxTokens,
                response_format = new Format { type = "json_object" },
                messages = new[]
                {
                    new Message { role = "system", content = system },
                    new Message { role = "user", content = user }
                }
            };

            request = new UnityWebRequest(Env("OPENAI_BASE_URL", "https://api.openai.com/v1") + "/chat/completions", "POST")
            {
                uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(JsonUtility.ToJson(body))),
                downloadHandler = new DownloadHandlerBuffer(),
                timeout = seconds
            };
            request.SetRequestHeader("Content-Type", "application/json");
            request.SetRequestHeader("Authorization", "Bearer " + Env("OPENAI_API_KEY", ""));
            request.SendWebRequest();
            Requests++;
        }

        // Returns true once the request has finished. Then either content or error is set.
        public bool TryFinish(out string content, out string error)
        {
            content = null;
            error = null;
            if (request == null || !request.isDone) return false;

            string text = request.downloadHandler.text;
            if (request.result != UnityWebRequest.Result.Success)
            {
                error = $"HTTP {request.responseCode}: {request.error}. {ShortText(text)}";
            }
            else
            {
                try
                {
                    var response = JsonUtility.FromJson<Response>(text);
                    content = response.choices[0].message.content;
                    if (response.usage != null)
                    {
                        InputTokens += response.usage.prompt_tokens;
                        OutputTokens += response.usage.completion_tokens;
                    }
                    if (string.IsNullOrWhiteSpace(content)) error = "Empty reply";
                }
                catch (Exception e)
                {
                    error = "Could not read the reply: " + e.Message;
                }
            }

            request.Dispose();
            request = null;
            return true;
        }

        // OpenAI's error text can contain part of the key, so hide anything that looks like one.
        static string ShortText(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            text = System.Text.RegularExpressions.Regex.Replace(text, @"sk-[^\s""']+", "sk-hidden").Replace("\n", " ");
            return text.Length > 300 ? text.Substring(0, 300) : text;
        }

        public void Dispose()
        {
            if (request == null) return;
            request.Abort();
            request.Dispose();
            request = null;
        }
    }
}
