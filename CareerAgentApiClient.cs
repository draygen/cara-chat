using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

using CaraChat.Shell;

namespace CaraChat;

/// <summary>Thin client for Career Agent's loopback API.</summary>
public sealed class CareerAgentApiClient
{
    private readonly HttpClient _http;
    public string BaseUrl { get; }

    public CareerAgentApiClient(string baseUrl)
    {
        BaseUrl = baseUrl.TrimEnd('/');
        _http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
    }

    public async Task<BackendHealth?> HealthAsync(CancellationToken ct = default)
    {
        try
        {
            using var resp = await _http.GetAsync($"{BaseUrl}/api/health", ct);
            if (!resp.IsSuccessStatusCode) return null;
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            var root = doc.RootElement;
            return new BackendHealth
            {
                Ok = root.TryGetProperty("ok", out var ok) && ok.GetBoolean(),
                Memory = root.TryGetProperty("memory", out var memory) && memory.GetBoolean(),
                Ollama = root.TryGetProperty("ollama", out var ollama) && ollama.GetBoolean(),
                ModelLoaded = root.TryGetProperty("model_loaded", out var loaded) && loaded.GetBoolean(),
                Backend = root.TryGetProperty("backend", out var backend)
                    ? backend.GetString() ?? "ollama"
                    : "ollama",
                Model = root.TryGetProperty("model", out var model) ? model.GetString() ?? "" : "",
                KeepAlive = root.TryGetProperty("keep_alive", out var keepAlive)
                    ? keepAlive.GetString() ?? ""
                    : "",
                App = root.TryGetProperty("app", out var app) ? app.GetString() ?? "" : "",
            };
        }
        catch { return null; }
    }

    public async Task<VoiceStatus> VoiceStatusAsync(CancellationToken ct = default)
    {
        try
        {
            using var resp = await _http.GetAsync($"{BaseUrl}/api/voice/status", ct);
            if (!resp.IsSuccessStatusCode) return new VoiceStatus();
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            var root = doc.RootElement;
            if (!root.TryGetProperty("enabled", out var enabled) || !enabled.GetBoolean())
                return new VoiceStatus();
            var selected = root.TryGetProperty("selected", out var selectedElement)
                ? selectedElement.GetString() ?? ""
                : "";
            if (!root.TryGetProperty("providers", out var providers)
                || providers.ValueKind != JsonValueKind.Array)
                return new VoiceStatus();
            foreach (var provider in providers.EnumerateArray())
            {
                var name = provider.TryGetProperty("name", out var nameElement)
                    ? nameElement.GetString() ?? ""
                    : "";
                if (!string.Equals(name, selected, StringComparison.OrdinalIgnoreCase))
                    continue;
                return new VoiceStatus
                {
                    Available = provider.TryGetProperty("available", out var available)
                        && available.GetBoolean(),
                    Provider = name,
                    Voice = provider.TryGetProperty("voice", out var voice)
                        ? voice.GetString() ?? ""
                        : "",
                };
            }
        }
        catch { }
        return new VoiceStatus();
    }

    public async Task<CareerSummary?> SummaryAsync(CancellationToken ct = default)
    {
        try
        {
            using var resp = await _http.GetAsync($"{BaseUrl}/api/summary", ct);
            if (!resp.IsSuccessStatusCode) return null;
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            var root = doc.RootElement;
            var jobs = 0;
            if (root.TryGetProperty("jobs_by_state", out var states)
                && states.ValueKind == JsonValueKind.Object)
                jobs = states.EnumerateObject().Sum(item => item.Value.GetInt32());
            var claims = root.TryGetProperty("claims", out var claimsElement)
                ? SumNumericProperties(claimsElement)
                : 0;
            var applications = root.TryGetProperty("applications", out var applicationsElement)
                ? SumNumericProperties(applicationsElement)
                : 0;
            return new CareerSummary { Jobs = jobs, Claims = claims, Applications = applications };
        }
        catch { return null; }
    }

    public async Task<List<ThreadInfo>> GetThreadsAsync()
    {
        var list = new List<ThreadInfo>();
        try
        {
            using var doc = JsonDocument.Parse(await _http.GetStringAsync($"{BaseUrl}/api/threads"));
            foreach (var t in doc.RootElement.GetProperty("threads").EnumerateArray())
            {
                list.Add(new ThreadInfo
                {
                    ThreadId = t.GetProperty("thread_id").GetString() ?? "",
                    Title = t.GetProperty("title").GetString() ?? "New chat",
                    MsgCount = t.TryGetProperty("msg_count", out var mc) ? mc.GetInt32() : 0,
                    LastTs = t.TryGetProperty("last_ts", out var lt) ? (lt.GetString() ?? "") : "",
                });
            }
        }
        catch { /* server down — caller shows empty */ }
        return list;
    }

    public async Task<List<ChatMessage>> GetThreadAsync(string threadId)
    {
        var msgs = new List<ChatMessage>();
        try
        {
            using var doc = JsonDocument.Parse(
                await _http.GetStringAsync($"{BaseUrl}/api/threads/{Uri.EscapeDataString(threadId)}"));
            foreach (var m in doc.RootElement.GetProperty("messages").EnumerateArray())
            {
                var role = m.GetProperty("role").GetString() ?? "assistant";
                var content = m.GetProperty("content").GetString() ?? "";
                // Strip the "/msg foo" marker rendering for readability.
                msgs.Add(new ChatMessage { Role = role, Text = content });
            }
        }
        catch { }
        return msgs;
    }

    /// <summary>Stream a chat turn. onToken fires per token; returns the
    /// (possibly new) thread id via onThread. Runs to completion or error.</summary>
    public async Task<CareerTurnResult> StreamChatAsync(
        string message, string? threadId, string sessionId, bool requestAudio,
        IReadOnlyList<PendingCareerAction>? confirmActions,
        FocusContext? focus,
        Action<string> onThread, Action<string> onToken, Action<string?> onDone,
        CancellationToken ct = default)
    {
        // `focus` carries the identifier of the object on screen and nothing
        // else — no title, no company, no posting text. Career Agent re-reads the
        // row itself, so the client cannot describe an object into existence and
        // a hostile posting cannot ride into the prompt on this path.
        var payload = JsonSerializer.Serialize(new
        {
            message,
            thread_id = threadId,
            session_id = sessionId,
            speak = requestAudio,
            confirm_actions = confirmActions?.Select(action => action.Payload).ToArray(),
            focus = focus is { IsValid: true } ? focus.ToRequestPayload() : null,
        });
        using var req = new HttpRequestMessage(HttpMethod.Post, $"{BaseUrl}/api/chat/stream")
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json"),
        };
        using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        resp.EnsureSuccessStatusCode();
        using var stream = await resp.Content.ReadAsStreamAsync(ct);
        using var reader = new StreamReader(stream);

        string ev = "";
        var turn = new CareerTurnResult();
        while (!reader.EndOfStream)
        {
            var line = await reader.ReadLineAsync();
            if (line == null) break;
            if (line.StartsWith("event:")) { ev = line[6..].Trim(); continue; }
            if (!line.StartsWith("data:")) continue;
            var data = line[5..].Trim();
            using var doc = JsonDocument.Parse(data);
            switch (ev)
            {
                case "meta":
                    onThread(doc.RootElement.GetProperty("thread_id").GetString() ?? "");
                    break;
                case "token":
                    onToken(doc.RootElement.GetProperty("t").GetString() ?? "");
                    break;
                case "error":
                    onDone(doc.RootElement.GetProperty("error").GetString() ?? "error");
                    return turn;
                case "result":
                    turn = ParseTurnResult(doc.RootElement);
                    break;
                case "done":
                    onDone(null);
                    return turn;
            }
        }
        onDone(null);
        return turn;
    }

    /// <summary>Fetch the WAV cached for a finished turn. If the short-lived
    /// cache entry has expired, synthesize the reply text again.</summary>
    public async Task<byte[]> GetSpeechAsync(
        VoiceAudio audio,
        string replyText,
        CancellationToken ct = default)
    {
        if (!string.IsNullOrWhiteSpace(audio.Url))
        {
            var uri = new Uri(new Uri($"{BaseUrl}/"), audio.Url);
            using var resp = await _http.GetAsync(uri, ct);
            if (resp.IsSuccessStatusCode)
                return await resp.Content.ReadAsByteArrayAsync(ct);
            if (resp.StatusCode != HttpStatusCode.NotFound)
                resp.EnsureSuccessStatusCode();
        }

        var payload = JsonSerializer.Serialize(new { text = replyText });
        using var fallback = await _http.PostAsync(
            $"{BaseUrl}/api/voice/speak",
            new StringContent(payload, Encoding.UTF8, "application/json"),
            ct);
        fallback.EnsureSuccessStatusCode();
        return await fallback.Content.ReadAsByteArrayAsync(ct);
    }

    private static VoiceAudio ParseVoiceAudio(JsonElement audio)
    {
        return new VoiceAudio
        {
            Available = audio.TryGetProperty("available", out var available)
                && available.GetBoolean(),
            Url = audio.TryGetProperty("url", out var url)
                && url.ValueKind == JsonValueKind.String ? url.GetString() : null,
            Digest = audio.TryGetProperty("digest", out var digest)
                && digest.ValueKind == JsonValueKind.String ? digest.GetString() : null,
            Reason = audio.TryGetProperty("reason", out var reason)
                && reason.ValueKind == JsonValueKind.String ? reason.GetString() : null,
        };
    }

    private static CareerTurnResult ParseTurnResult(JsonElement root)
    {
        VoiceAudio? audio = null;
        if (root.TryGetProperty("audio", out var audioElement)
            && audioElement.ValueKind == JsonValueKind.Object)
            audio = ParseVoiceAudio(audioElement);

        var actions = new List<string>();
        var jobs = new List<CareerJob>();
        var seenJobs = new HashSet<int>();
        if (root.TryGetProperty("results", out var resultItems)
            && resultItems.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in resultItems.EnumerateArray())
            {
                if (item.TryGetProperty("action", out var action)
                    && action.ValueKind == JsonValueKind.String)
                    actions.Add(action.GetString() ?? "action");
                if (!item.TryGetProperty("ok", out var ok) || !ok.GetBoolean()
                    || !item.TryGetProperty("result", out var result)
                    || result.ValueKind != JsonValueKind.Object)
                    continue;
                AddJobsFromResult(result, jobs, seenJobs);
            }
        }

        var pending = new List<PendingCareerAction>();
        if (root.TryGetProperty("needs_confirmation", out var pendingItems)
            && pendingItems.ValueKind == JsonValueKind.Array)
            foreach (var item in pendingItems.EnumerateArray())
                pending.Add(new PendingCareerAction
                {
                    Payload = item.Clone(),
                    Prompt = item.TryGetProperty("prompt", out var prompt)
                        ? prompt.GetString() ?? "Save the proposed change?"
                        : "Save the proposed change?",
                });

        return new CareerTurnResult
        {
            Audio = audio,
            Jobs = jobs,
            PendingActions = pending,
            Actions = actions,
            StateChanged = root.TryGetProperty("state_changed", out var changed)
                && changed.GetBoolean(),
        };
    }

    private static void AddJobsFromResult(
        JsonElement result, List<CareerJob> jobs, HashSet<int> seenJobs)
    {
        if (result.TryGetProperty("jobs", out var jobItems)
            && jobItems.ValueKind == JsonValueKind.Array)
            foreach (var job in jobItems.EnumerateArray()) AddJob(job, jobs, seenJobs);
        if (result.TryGetProperty("gaps", out var gaps) && gaps.ValueKind == JsonValueKind.Array)
            foreach (var gap in gaps.EnumerateArray())
                if (gap.TryGetProperty("examples", out var examples)
                    && examples.ValueKind == JsonValueKind.Array)
                    foreach (var job in examples.EnumerateArray()) AddJob(job, jobs, seenJobs);
        if (result.TryGetProperty("job_id", out _)) AddJob(result, jobs, seenJobs);
    }

    private static void AddJob(
        JsonElement job, List<CareerJob> jobs, HashSet<int> seenJobs)
    {
        if (!job.TryGetProperty("job_id", out var idElement)
            || !idElement.TryGetInt32(out var id) || !seenJobs.Add(id))
            return;
        double? score = null;
        if (job.TryGetProperty("score", out var scoreElement)
            && scoreElement.ValueKind == JsonValueKind.Number
            && scoreElement.TryGetDouble(out var parsedScore))
            score = parsedScore;
        jobs.Add(new CareerJob
        {
            JobId = id,
            Company = StringProperty(job, "company"),
            Title = StringProperty(job, "title"),
            Band = StringProperty(job, "band"),
            Arrangement = StringProperty(job, "arrangement"),
            State = StringProperty(job, "state"),
            Score = score,
            Location = StringProperty(job, "location"),
            Remote = job.TryGetProperty("remote", out var rem) && (rem.ValueKind == JsonValueKind.True || (rem.ValueKind == JsonValueKind.Number && rem.GetInt32() == 1)),
            Source = StringProperty(job, "source"),
            Url = StringProperty(job, "url"),
            DiscoveredAt = StringProperty(job, "discovered_at"),
        });
    }

    public async Task<List<CareerJob>> GetJobsAsync(string? state = null, bool remoteOnly = false, int limit = 100, CancellationToken ct = default)
    {
        var list = new List<CareerJob>();
        try
        {
            var url = $"{BaseUrl}/api/jobs?limit={limit}";
            if (!string.IsNullOrWhiteSpace(state)) url += $"&state={Uri.EscapeDataString(state)}";
            using var resp = await _http.GetAsync(url, ct);
            if (!resp.IsSuccessStatusCode) return list;
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            var root = doc.RootElement;
            if (root.TryGetProperty("jobs", out var jobsArray) && jobsArray.ValueKind == JsonValueKind.Array)
            {
                var seen = new HashSet<int>();
                foreach (var item in jobsArray.EnumerateArray())
                {
                    int id = 0;
                    if (item.TryGetProperty("id", out var idProp) && idProp.TryGetInt32(out var parsedId))
                        id = parsedId;
                    else if (item.TryGetProperty("job_id", out var jIdProp) && jIdProp.TryGetInt32(out var parsedJId))
                        id = parsedJId;

                    if (id <= 0 || !seen.Add(id)) continue;

                    double? score = null;
                    if (item.TryGetProperty("score", out var sc) && sc.ValueKind == JsonValueKind.Number && sc.TryGetDouble(out var sVal))
                        score = sVal;

                    bool remote = item.TryGetProperty("remote", out var rm) && (rm.ValueKind == JsonValueKind.True || (rm.ValueKind == JsonValueKind.Number && rm.GetInt32() == 1));

                    if (remoteOnly && !remote) continue;

                    list.Add(new CareerJob
                    {
                        JobId = id,
                        Company = StringProperty(item, "company"),
                        Title = StringProperty(item, "title"),
                        Band = StringProperty(item, "band"),
                        State = StringProperty(item, "state"),
                        Score = score,
                        Location = StringProperty(item, "location"),
                        Remote = remote,
                        Source = StringProperty(item, "source"),
                        Url = StringProperty(item, "url"),
                        DiscoveredAt = StringProperty(item, "discovered_at"),
                    });
                }
            }
        }
        catch { }
        return list;
    }

    public async Task<JobDetailResult?> GetJobDetailAsync(int jobId, CancellationToken ct = default)
    {
        try
        {
            using var resp = await _http.GetAsync($"{BaseUrl}/api/jobs/{jobId}", ct);
            if (!resp.IsSuccessStatusCode) return null;
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            var root = doc.RootElement;
            if (!root.TryGetProperty("job", out var jobObj)) return null;

            double? score = null;
            string band = "";
            if (root.TryGetProperty("score", out var scoreObj) && scoreObj.ValueKind == JsonValueKind.Object)
            {
                if (scoreObj.TryGetProperty("score", out var sVal) && sVal.ValueKind == JsonValueKind.Number) score = sVal.GetDouble();
                if (scoreObj.TryGetProperty("band", out var bVal) && bVal.ValueKind == JsonValueKind.String) band = bVal.GetString() ?? "";
            }

            bool remote = jobObj.TryGetProperty("remote", out var rm) && (rm.ValueKind == JsonValueKind.True || (rm.ValueKind == JsonValueKind.Number && rm.GetInt32() == 1));

            var job = new CareerJob
            {
                JobId = jobId,
                Company = StringProperty(jobObj, "company"),
                Title = StringProperty(jobObj, "title"),
                Band = band,
                State = StringProperty(jobObj, "state"),
                Score = score,
                Location = StringProperty(jobObj, "location"),
                Remote = remote,
                Source = StringProperty(jobObj, "source"),
                Url = StringProperty(jobObj, "url"),
                DiscoveredAt = StringProperty(jobObj, "discovered_at"),
            };

            var parsedObj = root.TryGetProperty("parsed", out var p) && p.ValueKind == JsonValueKind.Object ? p : default;
            var reqSkills = ReadStringList(parsedObj, "required_skills");
            var prefSkills = ReadStringList(parsedObj, "preferred_skills");
            var respList = ReadStringList(parsedObj, "responsibilities");
            var allowedStates = ReadStringList(root, "allowed_next_states");

            var appObj = root.TryGetProperty("application", out var a) && a.ValueKind == JsonValueKind.Object ? a : default;
            string appStatus = StringProperty(appObj, "status");

            return new JobDetailResult
            {
                Job = job,
                RawTextExcerpt = StringProperty(root, "raw_text_excerpt"),
                Seniority = StringProperty(parsedObj, "seniority"),
                YearsExperienceMin = parsedObj.TryGetProperty("years_experience_min", out var y) && y.ValueKind == JsonValueKind.Number ? y.GetDouble() : null,
                Compensation = StringProperty(parsedObj, "compensation"),
                RequiredSkills = reqSkills,
                PreferredSkills = prefSkills,
                Responsibilities = respList,
                AllowedNextStates = allowedStates,
                ApplicationStatus = appStatus,
                ConfirmationSource = StringProperty(appObj, "confirmation_source"),
            };
        }
        catch { return null; }
    }

    public async Task<List<EvidenceClaim>> GetClaimsAsync(string? status = null, int limit = 200, CancellationToken ct = default)
    {
        var list = new List<EvidenceClaim>();
        try
        {
            var url = $"{BaseUrl}/api/claims?limit={limit}";
            if (!string.IsNullOrWhiteSpace(status)) url += $"&status={Uri.EscapeDataString(status)}";
            using var resp = await _http.GetAsync(url, ct);
            if (!resp.IsSuccessStatusCode) return list;
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            if (doc.RootElement.TryGetProperty("claims", out var array) && array.ValueKind == JsonValueKind.Array)
            {
                foreach (var c in array.EnumerateArray())
                {
                    list.Add(new EvidenceClaim
                    {
                        Id = c.TryGetProperty("id", out var idProp) ? idProp.GetInt32() : 0,
                        Text = StringProperty(c, "text"),
                        Type = StringProperty(c, "type"),
                        Employer = StringProperty(c, "employer"),
                        Skills = ReadStringList(c, "skills"),
                        Status = StringProperty(c, "status"),
                        Source = StringProperty(c, "source"),
                    });
                }
            }
        }
        catch { }
        return list;
    }

    public async Task<List<EvidenceGap>> GetEvidenceGapsAsync(double minScore = 0.55, int limit = 15, CancellationToken ct = default)
    {
        var list = new List<EvidenceGap>();
        try
        {
            using var resp = await _http.GetAsync($"{BaseUrl}/api/gaps?min_score={minScore}&limit={limit}", ct);
            if (!resp.IsSuccessStatusCode) return list;
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            if (doc.RootElement.TryGetProperty("gaps", out var array) && array.ValueKind == JsonValueKind.Array)
            {
                foreach (var g in array.EnumerateArray())
                {
                    var examples = new List<CareerJob>();
                    if (g.TryGetProperty("examples", out var exArr) && exArr.ValueKind == JsonValueKind.Array)
                    {
                        var seen = new HashSet<int>();
                        foreach (var ex in exArr.EnumerateArray()) AddJob(ex, examples, seen);
                    }

                    list.Add(new EvidenceGap
                    {
                        Requirement = StringProperty(g, "requirement"),
                        EvidenceStatus = StringProperty(g, "evidence_status"),
                        AffectedJobs = g.TryGetProperty("affected_jobs", out var aff) ? aff.GetInt32() : 0,
                        BestScoreAffected = g.TryGetProperty("best_score_affected", out var bs) && bs.ValueKind == JsonValueKind.Number ? bs.GetDouble() : 0.0,
                        NoEvidenceOnRecord = g.TryGetProperty("no_evidence_on_record", out var ne) ? ne.GetInt32() : 0,
                        PartialEvidence = g.TryGetProperty("partial_evidence", out var pe) ? pe.GetInt32() : 0,
                        Examples = examples,
                    });
                }
            }
        }
        catch { }
        return list;
    }

    public async Task<List<PreferenceItem>> GetPreferencesAsync(CancellationToken ct = default)
    {
        var list = new List<PreferenceItem>();
        try
        {
            using var resp = await _http.GetAsync($"{BaseUrl}/api/agent/preferences", ct);
            if (!resp.IsSuccessStatusCode) return list;
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            if (doc.RootElement.TryGetProperty("preferences", out var prefs) && prefs.ValueKind == JsonValueKind.Object)
            {
                foreach (var prop in prefs.EnumerateObject())
                {
                    list.Add(new PreferenceItem
                    {
                        Key = prop.Name,
                        DisplayName = prop.Name.Replace('_', ' '),
                        ValueText = prop.Value.ToString(),
                    });
                }
            }
        }
        catch { }
        return list;
    }

    public async Task<bool> SetPreferenceAsync(string key, object value, string? reason = null, CancellationToken ct = default)
    {
        try
        {
            var payload = JsonSerializer.Serialize(new { key, value, reason });
            using var resp = await _http.PostAsync($"{BaseUrl}/api/agent/preferences", new StringContent(payload, Encoding.UTF8, "application/json"), ct);
            return resp.IsSuccessStatusCode;
        }
        catch { return false; }
    }

    public async Task<List<SourceStatusItem>> GetDiscoveryStatusAsync(CancellationToken ct = default)
    {
        var list = new List<SourceStatusItem>();
        try
        {
            using var resp = await _http.GetAsync($"{BaseUrl}/api/sources", ct);
            if (!resp.IsSuccessStatusCode) return list;
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            var root = doc.RootElement;
            if (root.TryGetProperty("jobs_by_source", out var sources) && sources.ValueKind == JsonValueKind.Object)
            {
                foreach (var s in sources.EnumerateObject())
                {
                    list.Add(new SourceStatusItem
                    {
                        Source = s.Name,
                        Count = s.Value.GetInt32(),
                        Status = "Active",
                    });
                }
            }
            if (root.TryGetProperty("sources_failing", out var failing) && failing.ValueKind == JsonValueKind.Array)
            {
                foreach (var f in failing.EnumerateArray())
                {
                    var name = StringProperty(f, "source");
                    var err = StringProperty(f, "error");
                    var existing = list.FirstOrDefault(x => x.Source.Equals(name, StringComparison.OrdinalIgnoreCase));
                    if (existing != null)
                    {
                        list.Remove(existing);
                        list.Add(new SourceStatusItem { Source = name, Count = existing.Count, Status = "Failing", Error = err });
                    }
                    else
                    {
                        list.Add(new SourceStatusItem { Source = name, Count = 0, Status = "Failing", Error = err });
                    }
                }
            }
        }
        catch { }
        return list;
    }

    /// <summary>The whole board: every state count, not the three totals.</summary>
    public async Task<CareerBoard?> BoardAsync(CancellationToken ct = default)
    {
        try
        {
            using var resp = await _http.GetAsync($"{BaseUrl}/api/summary", ct);
            if (!resp.IsSuccessStatusCode) return null;
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            var root = doc.RootElement;
            return new CareerBoard
            {
                JobsByState = CountMap(root, "jobs_by_state"),
                Claims = CountMap(root, "claims"),
                Applications = CountMap(root, "applications"),
                PendingApprovals = root.TryGetProperty("pending_approvals", out var pending)
                                   && pending.ValueKind == JsonValueKind.Number
                    ? pending.GetInt32() : 0,
                HasResume = root.TryGetProperty("seed_resume", out var seed)
                            && seed.ValueKind == JsonValueKind.Object,
            };
        }
        catch { return null; }
    }

    /// <summary>What the background worker has been doing while nobody watched.</summary>
    public async Task<List<WorkerTask>> WorkerTasksAsync(CancellationToken ct = default)
    {
        var activity = await GetSchedulerActivityAsync(ct);
        return activity.Tasks;
    }

    /// <summary>Authoritative scheduler state & execution activity ledger.</summary>
    public async Task<SchedulerActivityResponse> GetSchedulerActivityAsync(CancellationToken ct = default)
    {
        var result = new SchedulerActivityResponse();
        try
        {
            using var resp = await _http.GetAsync($"{BaseUrl}/api/worker", ct);
            if (!resp.IsSuccessStatusCode) return result;
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            var root = doc.RootElement;

            bool alive = root.TryGetProperty("scheduler_alive", out var aliveProp) && aliveProp.ValueKind == JsonValueKind.True;
            result = new SchedulerActivityResponse { SchedulerAlive = alive };

            if (root.TryGetProperty("tasks", out var tasksArray) && tasksArray.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in tasksArray.EnumerateArray())
                {
                    result.Tasks.Add(new WorkerTask
                    {
                        Task = StringProperty(item, "task"),
                        DisplayName = StringProperty(item, "display_name"),
                        IntervalSeconds = IntProperty(item, "interval_sec"),
                        Running = item.TryGetProperty("running", out var running) && running.ValueKind == JsonValueKind.True,
                        Runs = IntProperty(item, "runs"),
                        Failures = IntProperty(item, "failures"),
                        Status = StringProperty(item, "status"),
                        LastRunAt = StringProperty(item, "last_run_at"),
                        DurationMs = item.TryGetProperty("duration_ms", out var dur) && dur.ValueKind == JsonValueKind.Number ? dur.GetInt32() : null,
                        Summary = StringProperty(item, "summary"),
                        LastError = StringProperty(item, "last_error"),
                        SchedulerAlive = alive,
                        NextRunInSeconds = item.TryGetProperty("next_run_in_sec", out var nsec) && nsec.ValueKind == JsonValueKind.Number ? nsec.GetInt32() : null,
                    });
                }
            }

            if (root.TryGetProperty("recent_activity", out var actArray) && actArray.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in actArray.EnumerateArray())
                {
                    result.RecentActivity.Add(new WorkerActivityItem
                    {
                        Id = item.TryGetProperty("id", out var idProp) && idProp.ValueKind == JsonValueKind.Number ? idProp.GetInt64() : 0,
                        Timestamp = StringProperty(item, "ts"),
                        Task = StringProperty(item, "task"),
                        DisplayName = StringProperty(item, "display_name"),
                        Action = StringProperty(item, "action"),
                        Actor = StringProperty(item, "actor"),
                        Status = StringProperty(item, "status"),
                        DurationMs = item.TryGetProperty("duration_ms", out var dur) && dur.ValueKind == JsonValueKind.Number ? dur.GetInt32() : null,
                        Summary = StringProperty(item, "summary"),
                        Error = StringProperty(item, "error"),
                    });
                }
            }
        }
        catch { }
        return result;
    }

    /// <summary>Record that the user is starting an application, and get the URL.
    ///
    /// Deliberately does not mark the job applied — the endpoint records an
    /// intention. Confirmation arrives from the employer, through Gmail.</summary>
    public async Task<StartApplicationResult?> StartApplicationAsync(
        int jobId, CancellationToken ct = default)
    {
        try
        {
            using var resp = await _http.PostAsync(
                $"{BaseUrl}/api/jobs/{jobId}/apply", null, ct);
            var body = await resp.Content.ReadAsStringAsync(ct);
            if (!resp.IsSuccessStatusCode)
            {
                return new StartApplicationResult
                {
                    Ok = false, JobId = jobId,
                    Error = $"Career Agent returned {(int)resp.StatusCode}.",
                };
            }
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            return new StartApplicationResult
            {
                Ok = true,
                JobId = jobId,
                ApplyUrl = StringProperty(root, "apply_url"),
                Status = StringProperty(root, "status"),
                Note = StringProperty(root, "note"),
                SubmittedByAgent = BoolProperty(root, "submitted_by_agent"),
            };
        }
        catch (Exception exc)
        {
            return new StartApplicationResult
            {
                Ok = false, JobId = jobId,
                Error = $"Could not reach Career Agent: {exc.GetType().Name}",
            };
        }
    }

    /// <summary>Google Drive backup state for the System Health workspace.</summary>
    public async Task<BackupStatus?> GetBackupStatusAsync(CancellationToken ct = default)
    {
        try
        {
            using var resp = await _http.GetAsync($"{BaseUrl}/api/backup/status", ct);
            if (!resp.IsSuccessStatusCode) return null;
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            var root = doc.RootElement;

            var auth = root.TryGetProperty("authorization", out var a) && a.ValueKind == JsonValueKind.Object
                ? a : default;
            var folder = root.TryGetProperty("folder", out var f) && f.ValueKind == JsonValueKind.Object
                ? f : default;
            var retention = root.TryGetProperty("retention", out var r) && r.ValueKind == JsonValueKind.Object
                ? r : default;

            return new BackupStatus
            {
                Enabled = BoolProperty(root, "enabled"),
                Supported = !root.TryGetProperty("supported", out var sup) || sup.ValueKind != JsonValueKind.False,
                Authorized = BoolProperty(root, "authorized"),
                AuthorizationDetail = auth.ValueKind == JsonValueKind.Object ? StringProperty(auth, "detail") : "",
                Scope = auth.ValueKind == JsonValueKind.Object ? StringProperty(auth, "scope_note") : "",
                FolderName = folder.ValueKind == JsonValueKind.Object ? StringProperty(folder, "name") : "",
                FolderId = folder.ValueKind == JsonValueKind.Object ? StringProperty(folder, "id") : "",
                TaskName = StringProperty(root, "task"),
                Cadence = StringProperty(root, "cadence"),
                Running = BoolProperty(root, "running"),
                LastError = StringProperty(root, "last_error"),
                RetentionDaily = retention.ValueKind == JsonValueKind.Object ? IntProperty(retention, "daily") : 0,
                RetentionMonthly = retention.ValueKind == JsonValueKind.Object ? IntProperty(retention, "monthly") : 0,
                LastSuccess = ReadRun(root, "last_success"),
                LastAttempt = ReadRun(root, "last_attempt"),
            };
        }
        catch { return null; }
    }

    private static BackupRunSummary? ReadRun(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var item) || item.ValueKind != JsonValueKind.Object)
            return null;
        return new BackupRunSummary
        {
            Filename = StringProperty(item, "filename"),
            Status = StringProperty(item, "status"),
            Actor = StringProperty(item, "actor"),
            StartedAt = StringProperty(item, "started_at"),
            FinishedAt = StringProperty(item, "finished_at"),
            VerifiedAt = StringProperty(item, "verified_at"),
            ArchiveBytes = item.TryGetProperty("archive_bytes", out var bytes)
                           && bytes.ValueKind == JsonValueKind.Number ? bytes.GetInt64() : 0,
            FileCount = IntProperty(item, "file_count"),
            DriveFileId = StringProperty(item, "drive_file_id"),
            Error = StringProperty(item, "error"),
        };
    }

    private static bool BoolProperty(JsonElement element, string name)
        => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;

    /// <summary>Trigger a background worker task manually.</summary>
    public async Task<bool> RunWorkerTaskAsync(string taskName, CancellationToken ct = default)
    {
        try
        {
            using var resp = await _http.PostAsync($"{BaseUrl}/api/worker/run/{Uri.EscapeDataString(taskName)}", null, ct);
            return resp.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }

    private static Dictionary<string, int> CountMap(JsonElement root, string name)
    {
        var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        if (!root.TryGetProperty(name, out var element)
            || element.ValueKind != JsonValueKind.Object) return map;
        foreach (var property in element.EnumerateObject())
            if (property.Value.ValueKind == JsonValueKind.Number
                && property.Value.TryGetInt32(out var count))
                map[property.Name] = count;
        return map;
    }

    private static int IntProperty(JsonElement element, string name)
        => element.TryGetProperty(name, out var value)
           && value.ValueKind == JsonValueKind.Number
           && value.TryGetInt32(out var number) ? number : 0;

    /// <summary>
    /// Run one action the backend publishes to the desktop client.
    ///
    /// Unlike the readers above, this one does not swallow failures. A read that
    /// returns nothing shows an empty list, which is honest; a button that
    /// silently does nothing is a lie about whether the change was recorded.
    /// The backend refuses anything outside its own allowlist, so a 403 here
    /// means the client asked for something it is not allowed to do — worth
    /// showing rather than hiding.
    /// </summary>
    public async Task<ActionOutcome> RunActionAsync(
        string action, object args, CancellationToken ct = default)
    {
        try
        {
            var payload = JsonSerializer.Serialize(new { action, args });
            using var resp = await _http.PostAsync(
                $"{BaseUrl}/api/agent/action",
                new StringContent(payload, Encoding.UTF8, "application/json"), ct);
            var body = await resp.Content.ReadAsStringAsync(ct);
            if (!resp.IsSuccessStatusCode)
                return ActionOutcome.Failed(DetailFrom(body, resp.StatusCode));

            using var doc = JsonDocument.Parse(body);
            var result = doc.RootElement.TryGetProperty("result", out var value)
                ? value.Clone()
                : default;
            return ActionOutcome.Succeeded(result);
        }
        catch (Exception exc)
        {
            return ActionOutcome.Failed(exc.Message);
        }
    }

    /// <summary>FastAPI puts the refusal in `detail`. Fall back to the status.</summary>
    private static string DetailFrom(string body, HttpStatusCode status)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            var detail = StringProperty(doc.RootElement, "detail");
            if (!string.IsNullOrWhiteSpace(detail)) return detail;
        }
        catch { }
        return $"the backend refused that ({(int)status})";
    }

    private static List<string> ReadStringList(JsonElement parent, string propertyName)
    {
        var result = new List<string>();
        if (parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(propertyName, out var array) && array.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in array.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.String)
                {
                    var val = item.GetString();
                    if (!string.IsNullOrWhiteSpace(val)) result.Add(val);
                }
            }
        }
        return result;
    }

    private static string StringProperty(JsonElement element, string name)
        => element.TryGetProperty(name, out var value)
           && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? ""
            : "";

    private static int SumNumericProperties(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out var number))
            return number;
        if (element.ValueKind != JsonValueKind.Object) return 0;
        return element.EnumerateObject().Sum(property =>
            property.Value.ValueKind == JsonValueKind.Number
            && property.Value.TryGetInt32(out var value) ? value : 0);
    }
}

