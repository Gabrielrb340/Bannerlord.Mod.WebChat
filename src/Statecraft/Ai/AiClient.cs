using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Statecraft.Config;
using Statecraft.Infrastructure;

namespace Statecraft.Ai
{
    /// <summary>One chat request (system + user), already rendered.</summary>
    public sealed class AiRequest
    {
        public string Tag { get; set; } = "ai";
        public string Model { get; set; }
        public string System { get; set; }
        public string User { get; set; }
        public float Temperature { get; set; } = 0.4f;
        public int MaxTokens { get; set; } = 2000;
    }

    public sealed class AiResult
    {
        public bool Ok { get; set; }
        public string Text { get; set; }
        public string Error { get; set; }
        public int PromptTokens { get; set; }
        public int CompletionTokens { get; set; }
        public long Milliseconds { get; set; }
        /// <summary>choices[0].finish_reason ("stop", "length"...).</summary>
        public string FinishReason { get; set; }
    }

    /// <summary>
    /// Minimal OpenAI-compatible client (/chat/completions), used for NanoGPT (Ai.BaseUrl). Runs OFF the main thread:
    /// callers build the prompt on the main thread, await this, and apply the result through MainThread.Post.
    /// The API key goes only into the Authorization header: never logged, never in exceptions we write.
    /// Budget: Ai.MaxCallsPerDay (per game day) and Ai.MaxParallelRequests.
    /// </summary>
    public static class AiClient
    {
        private static readonly HttpClient Http = CreateHttp();
        private static readonly Regex ThinkBlock = new Regex(@"<think(?:ing)?>.*?</think(?:ing)?>", RegexOptions.Singleline | RegexOptions.IgnoreCase);
        private static readonly Regex Fence = new Regex(@"```(?:json)?", RegexOptions.IgnoreCase);
        private static readonly Regex TrailingComma = new Regex(@",\s*([}\]])");
        private static int _inFlight;
        private static int _budgetDay = -1;
        private static int _callsToday;

        public static int InFlight => _inFlight;
        public static int CallsToday => _callsToday;
        public static string LastError { get; private set; }

        /// <summary>Enabled, has a key and a URL. (General.Mode only concerns the lord AI decisions.)</summary>
        public static bool IsConnected =>
            StatecraftConfig.IsLoaded && StatecraftConfig.ExternalAi.Enabled &&
            !string.IsNullOrWhiteSpace(StatecraftConfig.ExternalAi.ApiKey) && !string.IsNullOrWhiteSpace(StatecraftConfig.ExternalAi.BaseUrl);

        /// <summary>Whether one more call may start now (main thread; counts the call if so).</summary>
        public static bool TryReserve(int gameDay, out string why, bool ignoreDailyLimit = false)
        {
            why = null;
            if (!IsConnected) { why = "external AI not enabled or no API key"; return false; }
            if (_budgetDay != gameDay) { _budgetDay = gameDay; _callsToday = 0; }
            var max = StatecraftConfig.ExternalAi.MaxCallsPerDay;
            if (!ignoreDailyLimit && max > 0 && _callsToday >= max) { why = $"daily call limit reached ({max})"; return false; }
            if (_inFlight >= Math.Max(1, StatecraftConfig.ExternalAi.MaxParallelRequests)) { why = "too many requests in flight"; return false; }
            _callsToday++;
            Interlocked.Increment(ref _inFlight);
            return true;
        }

        /// <summary>Sends a reserved call. ALWAYS call after a successful TryReserve (it releases the slot).</summary>
        public static async Task<AiResult> SendAsync(AiRequest request)
        {
            // Settings are read here, on whichever thread: they are plain values (no game objects).
            var url = StatecraftConfig.ExternalAi.BaseUrl.TrimEnd('/') + "/chat/completions";
            var key = StatecraftConfig.ExternalAi.ApiKey;
            var timeout = Math.Max(3, StatecraftConfig.ExternalAi.TimeoutSeconds);
            var model = string.IsNullOrWhiteSpace(request.Model) ? StatecraftConfig.ExternalAi.Model : request.Model;
            var logTraffic = StatecraftConfig.ExternalAi.LogTraffic;
            var jsonMode = StatecraftConfig.ExternalAi.JsonMode;
            var watch = Stopwatch.StartNew();
            var result = new AiResult();
            try
            {
                if (string.IsNullOrWhiteSpace(model)) throw new InvalidOperationException("no model configured (Ai.Model)");
                var body = new JObject
                {
                    ["model"] = model,
                    ["temperature"] = request.Temperature,
                    ["max_tokens"] = request.MaxTokens,
                    ["messages"] = new JArray
                    {
                        new JObject { ["role"] = "system", ["content"] = request.System ?? "" },
                        new JObject { ["role"] = "user", ["content"] = request.User ?? "" },
                    },
                };
                if (jsonMode) body["response_format"] = new JObject { ["type"] = "json_object" };
                using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(timeout)))
                using (var message = new HttpRequestMessage(HttpMethod.Post, url))
                {
                    message.Headers.TryAddWithoutValidation("Authorization", "Bearer " + key);
                    message.Content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8, "application/json");
                    using (var response = await Http.SendAsync(message, cts.Token).ConfigureAwait(false))
                    {
                        var text = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                        if (!response.IsSuccessStatusCode)
                            throw new InvalidOperationException($"HTTP {(int)response.StatusCode}: {Trim(text, 300)}");
                        var json = JObject.Parse(text);
                        var content = (string)json.SelectToken("choices[0].message.content");
                        // Reasoning models may put their thinking inside the content: drop it.
                        result.Text = content == null ? null : ThinkBlock.Replace(content, "").Trim();
                        result.FinishReason = (string)json.SelectToken("choices[0].finish_reason");
                        result.PromptTokens = (int?)json.SelectToken("usage.prompt_tokens") ?? 0;
                        result.CompletionTokens = (int?)json.SelectToken("usage.completion_tokens") ?? 0;
                        var thought = json.SelectToken("choices[0].message.reasoning") ?? json.SelectToken("choices[0].message.reasoning_content");
                        result.Ok = !string.IsNullOrWhiteSpace(result.Text);
                        if (!result.Ok)
                            result.Error = result.FinishReason == "length"
                                ? $"answer cut at max_tokens ({request.MaxTokens}){(thought != null || (content ?? "").Contains("<think") ? " while the model was still thinking" : "")}: raise the feature's MaxTokens or use a model without reasoning"
                                : "empty answer";
                        else if (result.FinishReason == "length")
                            result.Error = $"answer cut at max_tokens ({request.MaxTokens}); the JSON is probably incomplete";
                    }
                }
            }
            catch (TaskCanceledException)
            {
                result.Error = $"timeout after {timeout}s";
            }
            catch (Exception ex)
            {
                result.Error = ex.Message;
            }
            finally
            {
                Interlocked.Decrement(ref _inFlight);
                result.Milliseconds = watch.ElapsedMilliseconds;
            }

            if (!result.Ok) LastError = $"{request.Tag}: {result.Error}";
            ModLog.Info($"AI [{request.Tag}] {(result.Ok ? "ok" : "FAILED: " + result.Error)} - model {model}, {result.PromptTokens}+{result.CompletionTokens} tokens, {result.Milliseconds} ms" +
                        (result.Ok && result.Error != null ? $" (warning: {result.Error})" : "") + ".");
            if (logTraffic) WriteTraffic(request, model, result);
            return result;
        }

        /// <summary>
        /// Takes the JSON object out of an answer that may come wrapped in ```json fences, prose or &lt;think&gt; blocks,
        /// and forgives trailing commas. On failure the raw answer is saved to ai_last_failure.txt (always, not only with LogTraffic).
        /// </summary>
        public static JObject ExtractJson(string text, string tag = "ai")
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            var clean = Fence.Replace(ThinkBlock.Replace(text, ""), "").Trim();
            var start = clean.IndexOf('{');
            var end = clean.LastIndexOf('}');
            if (start >= 0 && end > start)
            {
                var body = clean.Substring(start, end - start + 1);
                var parsed = TryParse(body) ?? TryParse(TrailingComma.Replace(body, "$1"));
                if (parsed != null) return parsed;
                // Prose with braces before the JSON: try every '{' as a start, reading exactly one object.
                for (var i = clean.IndexOf('{', start + 1); i >= 0; i = clean.IndexOf('{', i + 1))
                {
                    parsed = TryParseFirstObject(clean.Substring(i));
                    if (parsed != null) return parsed;
                }
            }
            SaveFailure(tag, text);
            return null;
        }

        private static JObject TryParse(string json)
        {
            try { return JObject.Parse(json); }
            catch (JsonException) { return null; }
        }

        private static JObject TryParseFirstObject(string text)
        {
            try
            {
                using (var reader = new JsonTextReader(new StringReader(TrailingComma.Replace(text, "$1"))))
                    return reader.Read() && reader.TokenType == JsonToken.StartObject ? JObject.Load(reader) : null;
            }
            catch (JsonException) { return null; }
        }

        /// <summary>Configs/Statecraft/ai_last_failure.txt: the last answer that could not be read (never the key).</summary>
        public static string FailurePath => Path.Combine(ModPaths.UserDataDirectory, "ai_last_failure.txt");

        private static void SaveFailure(string tag, string text)
        {
            try
            {
                Directory.CreateDirectory(ModPaths.UserDataDirectory);
                File.WriteAllText(FailurePath, $"===== {DateTime.Now:yyyy-MM-dd HH:mm:ss} [{tag}] unreadable answer\n{text}\n", new UTF8Encoding(false));
                ModLog.Warn($"AI [{tag}]: answer is not valid JSON; saved to {FailurePath}");
            }
            catch (Exception ex) { ModLog.Warn("AI: could not write ai_last_failure.txt: " + ex.Message); }
        }

        public static int EstimateTokens(string text) => string.IsNullOrEmpty(text) ? 0 : (text.Length + 3) / 4;

        private static HttpClient CreateHttp()
        {
            // .NET Framework 4.7.2 may not offer TLS 1.2 by default on every machine.
            try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; }
            catch (NotSupportedException) { }
            return new HttpClient { Timeout = Timeout.InfiniteTimeSpan }; // per-call timeout via CancellationToken
        }

        /// <summary>Ai.LogTraffic: full prompt and answer (never the key) in Configs/Statecraft/ai_traffic.log, for tuning prompts.</summary>
        private static void WriteTraffic(AiRequest request, string model, AiResult result)
        {
            try
            {
                var path = Path.Combine(ModPaths.UserDataDirectory, "ai_traffic.log");
                var sb = new StringBuilder();
                sb.AppendLine($"===== {DateTime.Now:yyyy-MM-dd HH:mm:ss} [{request.Tag}] model={model} ok={result.Ok} {result.Milliseconds}ms tokens={result.PromptTokens}+{result.CompletionTokens}");
                sb.AppendLine("--- SYSTEM"); sb.AppendLine(request.System);
                sb.AppendLine("--- USER"); sb.AppendLine(request.User);
                sb.AppendLine("--- ANSWER"); sb.AppendLine(result.Ok ? result.Text : "ERROR: " + result.Error);
                lock (Http) File.AppendAllText(path, sb.ToString(), new UTF8Encoding(false));
            }
            catch (Exception ex)
            {
                ModLog.Warn("AI: could not write ai_traffic.log: " + ex.Message);
            }
        }

        private static string Trim(string s, int max) => s == null ? "" : s.Length <= max ? s : s.Substring(0, max) + "...";
    }
}
