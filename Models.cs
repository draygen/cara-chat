using System;
using System.Collections.Generic;
using System.Linq;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace CaraChat;

/// <summary>One chat bubble. Text is mutable + observable so streamed tokens
/// can append live while the bubble is already on screen.</summary>
public sealed class ChatMessage : INotifyPropertyChanged
{
    public string Role { get; init; } = "assistant"; // "user" | "assistant"

    private string _text = "";
    public string Text
    {
        get => _text;
        set { _text = value; OnPropertyChanged(); OnPropertyChanged(nameof(AutomationName)); }
    }

    public bool IsUser => Role == "user";
    public string AutomationName => $"{Role}: {Text}";

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? n = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
}

/// <summary>A conversation in the sidebar.</summary>
public sealed class ThreadInfo
{
    public string ThreadId { get; init; } = "";
    public string Title { get; init; } = "New chat";
    public int MsgCount { get; init; }
    public string LastTs { get; init; } = "";

    public string Subtitle
    {
        get
        {
            int n = MsgCount / 2;
            return n <= 0 ? "" : (n == 1 ? "1 message" : $"{n} messages");
        }
    }

    public string AutomationName => $"Conversation: {Title}; {Subtitle}";
}

/// <summary>Current state of the local Career Agent backend.</summary>
public sealed class BackendHealth
{
    public bool Ok { get; init; }
    public bool Memory { get; init; }
    public bool Ollama { get; init; }
    public bool ModelLoaded { get; init; }
    public string Backend { get; init; } = "ollama";
    public string Model { get; init; } = "";
    public string KeepAlive { get; init; } = "";
    public string App { get; init; } = "";

    public string ModelLabel
    {
        get
        {
            if (Model.Contains("Qwen3.5-9B", StringComparison.OrdinalIgnoreCase))
                return Model.Contains("Q8_0", StringComparison.OrdinalIgnoreCase)
                    ? "Qwen3.5-9B · Q8_0"
                    : "Qwen3.5-9B";
            return string.IsNullOrWhiteSpace(Model) ? "model unavailable" : Model;
        }
    }
}

public sealed class CareerSummary
{
    public int Jobs { get; init; }
    public int Claims { get; init; }
    public int Applications { get; init; }

    public string Label => $"{Jobs} jobs · {Claims} claims · {Applications} applications";
}

/// <summary>Descriptor for audio synthesized from a completed, validated reply.</summary>
public sealed class VoiceAudio
{
    public bool Available { get; init; }
    public string? Url { get; init; }
    public string? Digest { get; init; }
    public string? Reason { get; init; }
}

public sealed class VoiceStatus
{
    public bool Available { get; init; }
    public string Provider { get; init; } = "";
    public string Voice { get; init; } = "";

    public string Label => Available && !string.IsNullOrWhiteSpace(Voice)
        ? $"{Provider} · {Voice}"
        : "voice unavailable";
}

/// <summary>A job row returned by the deterministic Career Agent action layer.</summary>
public sealed class CareerJob
{
    public int JobId { get; init; }
    public string Company { get; init; } = "";
    public string Title { get; init; } = "";
    public string Band { get; init; } = "";
    public string Arrangement { get; init; } = "";
    public string State { get; init; } = "";
    public double? Score { get; init; }
    public string Location { get; init; } = "";
    public bool Remote { get; init; }
    public string Source { get; init; } = "";
    public string Url { get; init; } = "";
    public string DiscoveredAt { get; init; } = "";

    public string Detail
    {
        get
        {
            var parts = new List<string>();
            if (Score is not null) parts.Add($"{Score:P0}");
            if (Remote) parts.Add("Remote");
            else if (!string.IsNullOrWhiteSpace(Location)) parts.Add(Location);
            if (!string.IsNullOrWhiteSpace(Band)) parts.Add(Band);
            if (!string.IsNullOrWhiteSpace(Arrangement)) parts.Add(Arrangement.Replace('_', ' ').ToLowerInvariant());
            if (!string.IsNullOrWhiteSpace(State)) parts.Add(State.Replace('_', ' ').ToLowerInvariant());
            return string.Join(" · ", parts);
        }
    }

    /// <summary>The score as a person reads it. Unscored is said, not zeroed.</summary>
    public string ScoreText => Score.HasValue ? $"{Score.Value:P0}" : "—";

    public string AutomationName => $"Job: {Company} — {Title}; {Detail}";
}

/// <summary>Detailed view model for a single selected job.</summary>
public sealed class JobDetailResult
{
    public required CareerJob Job { get; init; }
    public string RawTextExcerpt { get; init; } = "";
    public string Seniority { get; init; } = "";
    public double? YearsExperienceMin { get; init; }
    public string Compensation { get; init; } = "";
    public IReadOnlyList<string> RequiredSkills { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> PreferredSkills { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> Responsibilities { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> MatchedSkills { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> MissingSkills { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> AllowedNextStates { get; init; } = Array.Empty<string>();
    public string ApplicationStatus { get; init; } = "";
    public string ConfirmationSource { get; init; } = "";

    /// <summary>How the application reads to a person.
    ///
    /// The distinction that matters is *who says so*: an employer's own
    /// acknowledgement and the user's recollection are both good evidence and
    /// they are not the same evidence, so the panel never renders them
    /// identically.</summary>
    public string ApplicationSummary => ApplicationStatus switch
    {
        "" or "NOT_APPLIED" => "",
        "APPLY_STARTED" => "Application started — not submitted yet",
        "APPLIED_UNCONFIRMED" => "Applied (your record — no employer confirmation yet)",
        "APPLIED" => ConfirmationSource == "GMAIL_CONFIRMED"
            ? "Applied — confirmed by the employer"
            : "Applied",
        "IN_PROGRESS" => "In progress",
        "REJECTED" => "Rejected",
        "OFFER" => "Offer",
        "WITHDRAWN" => "Withdrawn",
        _ => ApplicationStatus.Replace('_', ' '),
    };
}

/// <summary>The result of pressing Apply.
///
/// <see cref="ApplyUrl"/> is the employer's own page. Cara opens it; the user
/// fills it in. Nothing here asserts that an application was submitted — see
/// <see cref="Note"/>, which says so in the words the user will read.</summary>
public sealed class StartApplicationResult
{
    public bool Ok { get; init; }
    public int JobId { get; init; }
    public string ApplyUrl { get; init; } = "";
    public string Status { get; init; } = "";
    public string Note { get; init; } = "";
    public string Error { get; init; } = "";
    public bool SubmittedByAgent { get; init; }
}

public sealed class EvidenceGap
{
    public string Requirement { get; init; } = "";
    public string EvidenceStatus { get; init; } = "";
    public int AffectedJobs { get; init; }
    public double BestScoreAffected { get; init; }
    public int NoEvidenceOnRecord { get; init; }
    public int PartialEvidence { get; init; }
    public IReadOnlyList<CareerJob> Examples { get; init; } = Array.Empty<CareerJob>();

    public string AutomationName => $"Gap: {Requirement}; {AffectedJobs} jobs affected";
}

public sealed class EvidenceClaim
{
    public int Id { get; init; }
    public string Text { get; init; } = "";
    public string Type { get; init; } = "";
    public string Employer { get; init; } = "";
    public IReadOnlyList<string> Skills { get; init; } = Array.Empty<string>();
    public string Status { get; init; } = "";
    public string Source { get; init; } = "";

    public string AutomationName => $"Claim: {Text}; Status {Status}";
}

public sealed class PreferenceItem
{
    public string Key { get; init; } = "";
    public string DisplayName { get; init; } = "";
    public string ValueText { get; init; } = "";
    public string Description { get; init; } = "";
}

public sealed class SourceStatusItem
{
    public string Source { get; init; } = "";
    public int Count { get; init; }
    public string Status { get; init; } = "OK";
    public string Error { get; init; } = "";
}

/// <summary>The exact approval payload is retained so “yes” executes the
/// previously proposed action without asking a model to reinterpret it.</summary>
public sealed class PendingCareerAction
{
    public JsonElement Payload { get; init; }
    public string Prompt { get; init; } = "Save the proposed change?";
}

public sealed class CareerTurnResult
{
    public VoiceAudio? Audio { get; init; }
    public IReadOnlyList<CareerJob> Jobs { get; init; } = Array.Empty<CareerJob>();
    public IReadOnlyList<PendingCareerAction> PendingActions { get; init; }
        = Array.Empty<PendingCareerAction>();
    public IReadOnlyList<string> Actions { get; init; } = Array.Empty<string>();
    public bool StateChanged { get; init; }
}


/// <summary>
/// What came back from a button press.
///
/// Carries the failure text rather than a bare bool: when Cara refuses to do
/// something, the reason is the useful part, and the alternative — a button
/// that quietly does nothing — is what this replaced.
/// </summary>
public sealed class ActionOutcome
{
    public bool Ok { get; init; }
    public string Error { get; init; } = "";
    public JsonElement Result { get; init; }

    public static ActionOutcome Succeeded(JsonElement result)
        => new() { Ok = true, Result = result };

    public static ActionOutcome Failed(string error)
        => new() { Ok = false, Error = error };
}

/// <summary>One number on the Home workspace, with the click that opens it.</summary>
public sealed class HomeStat
{
    public required string Label { get; init; }
    public required string Value { get; init; }
    public string Caption { get; init; } = "";
    public string Glyph { get; init; } = "";
    public string AutomationName => $"{Label}: {Value}. {Caption}";
}

/// <summary>
/// The full /api/summary payload, kept in the shape the backend sends it.
///
/// <see cref="CareerSummary"/> flattens the same endpoint to three totals for
/// the status strip. Home needs the breakdown — how many are waiting on a
/// reply, how many need review — and flattening first, then trying to recover
/// it, would mean inventing numbers.
/// </summary>
public sealed class CareerBoard
{
    public IReadOnlyDictionary<string, int> JobsByState { get; init; }
        = new Dictionary<string, int>();
    public IReadOnlyDictionary<string, int> Claims { get; init; }
        = new Dictionary<string, int>();
    public IReadOnlyDictionary<string, int> Applications { get; init; }
        = new Dictionary<string, int>();
    public int PendingApprovals { get; init; }
    public bool HasResume { get; init; }

    public int TotalJobs => JobsByState.Values.Sum();
    public int TotalClaims => Claims.Values.Sum();
    public int TotalApplications => Applications.Values.Sum();

    public int Count(params string[] states)
        => states.Sum(state => JobsByState.TryGetValue(state, out var n) ? n : 0);
}

/// <summary>One background task, as the worker reports it.</summary>
public sealed class WorkerTask
{
    public string Task { get; init; } = "";
    public string DisplayName { get; init; } = "";
    public int IntervalSeconds { get; init; }
    public bool Running { get; init; }
    public int Runs { get; init; }
    public int Failures { get; init; }
    public string Status { get; init; } = "never_run";
    public string LastRunAt { get; init; } = "";
    public int? DurationMs { get; init; }
    public string Summary { get; init; } = "";
    public string LastError { get; init; } = "";
    public bool SchedulerAlive { get; init; }
    public int? NextRunInSeconds { get; init; }

    public string Title => !string.IsNullOrWhiteSpace(DisplayName)
        ? DisplayName
        : string.Join(" ", Task.Split('_').Select(word => word.Length == 0 ? word : char.ToUpperInvariant(word[0]) + word.Substring(1)));

    /// <summary>Cadence in the words a person uses for it.</summary>
    public string Cadence => IntervalSeconds switch
    {
        <= 0 => "on demand",
        < 3600 => $"every {IntervalSeconds / 60} min",
        3600 => "hourly",
        < 86400 => $"every {IntervalSeconds / 3600} h",
        86400 => "daily",
        _ => $"every {IntervalSeconds / 86400} days",
    };

    public bool IsHealthy => Status == "ok" || (Failures == 0 && string.IsNullOrWhiteSpace(LastError) && Status != "error");

    public string StatusText => Running ? "Running"
        : Status == "error" || !IsHealthy ? "Failed"
        : Status == "ok" ? "Success"
        : Runs > 0 ? "Completed"
        : "Never Run";

    public string StatusColor => Running ? "#8CB4FF"
        : Status == "error" || !IsHealthy ? "#FF6B6B"
        : Status == "ok" ? "#4EAD68"
        : "#8A909D";

    public string NextRunText => !SchedulerAlive
        ? "Offline"
        : NextRunInSeconds.HasValue
            ? (NextRunInSeconds.Value <= 0 ? "due now" : $"in {NextRunInSeconds.Value / 60 + 1} min")
            : "not scheduled";

    public string DurationText => DurationMs.HasValue
        ? (DurationMs.Value >= 1000 ? $"{DurationMs.Value / 1000.0:F1}s" : $"{DurationMs.Value}ms")
        : "-";

    public string LastRunText => !string.IsNullOrWhiteSpace(LastRunAt)
        ? (DateTime.TryParse(LastRunAt, out var dt) ? dt.ToLocalTime().ToString("g") : LastRunAt)
        : "Never";

    public string SummaryText => !string.IsNullOrWhiteSpace(Summary)
        ? Summary
        : (!string.IsNullOrWhiteSpace(LastError) ? LastError : "No execution summary");

    public string AutomationName => $"{Title}, {Cadence}, {StatusText}";
}

/// <summary>One background execution event from the activity ledger.</summary>
public sealed class WorkerActivityItem
{
    public long Id { get; init; }
    public string Timestamp { get; init; } = "";
    public string Task { get; init; } = "";
    public string DisplayName { get; init; } = "";
    public string Action { get; init; } = "";
    public string Actor { get; init; } = "";
    public string Status { get; init; } = "";
    public int? DurationMs { get; init; }
    public string Summary { get; init; } = "";
    public string Error { get; init; } = "";

    public string TimeFormatted => !string.IsNullOrWhiteSpace(Timestamp)
        ? (DateTime.TryParse(Timestamp, out var dt) ? dt.ToLocalTime().ToString("HH:mm:ss") : Timestamp)
        : "";

    public string Title => !string.IsNullOrWhiteSpace(DisplayName)
        ? DisplayName
        : Task;

    public string StatusColor => Status == "error" ? "#FF6B6B"
        : Status == "skipped" ? "#EAA14E"
        : "#4EAD68";

    public string DurationText => DurationMs.HasValue
        ? (DurationMs.Value >= 1000 ? $"{DurationMs.Value / 1000.0:F1}s" : $"{DurationMs.Value}ms")
        : "";
}

/// <summary>Google Drive disaster-recovery backup state.
///
/// Read-only. Starting a backup is not a method on this type — it is
/// <see cref="CareerAgentApiClient.RunWorkerTaskAsync"/> with the backup task
/// name, the same manual execution path every other scheduled task uses.</summary>
public sealed class BackupStatus
{
    public bool Enabled { get; init; }
    public bool Supported { get; init; } = true;
    public bool Authorized { get; init; }
    public string AuthorizationDetail { get; init; } = "";
    public string Scope { get; init; } = "";
    public string FolderName { get; init; } = "";
    public string FolderId { get; init; } = "";
    public string TaskName { get; init; } = "backup_drive";
    public string Cadence { get; init; } = "";
    public bool Running { get; init; }
    public string LastError { get; init; } = "";
    public int RetentionDaily { get; init; }
    public int RetentionMonthly { get; init; }

    public BackupRunSummary? LastSuccess { get; init; }
    public BackupRunSummary? LastAttempt { get; init; }

    /// <summary>Whether the backup panel should read as healthy.</summary>
    public bool IsHealthy => Enabled && Supported && Authorized
                             && LastSuccess != null
                             && (LastAttempt == null || LastAttempt.Status is "ok" or "running");

    public string AuthorizationText => !Enabled ? "Backups disabled"
        : !Supported ? "Unsupported database"
        : Authorized ? "Authorized" : "Not authorized";

    public string AuthorizationColor => !Enabled ? "#8A909D"
        : Authorized ? "#4EAD68" : "#EAA14E";

    public string ActivityText => Running ? "Backing up now…" : "Idle";

    public string LastSuccessText => LastSuccess == null
        ? "No verified backup yet"
        : $"{LastSuccess.FinishedText} — {LastSuccess.SizeText}, {LastSuccess.FileCount} files";

    public string LastAttemptText => LastAttempt == null
        ? "Never attempted"
        : $"{LastAttempt.StartedText} — {LastAttempt.Status}";

    public string BackupNameText => LastSuccess?.Filename ?? "-";

    public string RetentionText => RetentionDaily > 0
        ? $"{RetentionDaily} daily, {RetentionMonthly} monthly"
        : "-";

    public string ErrorText => string.IsNullOrWhiteSpace(LastError) ? "" : LastError;
    public bool HasError => !string.IsNullOrWhiteSpace(LastError);
}

/// <summary>One backup attempt, as the ledger recorded it.</summary>
public sealed class BackupRunSummary
{
    public string Filename { get; init; } = "";
    public string Status { get; init; } = "";
    public string Actor { get; init; } = "";
    public string StartedAt { get; init; } = "";
    public string FinishedAt { get; init; } = "";
    public string VerifiedAt { get; init; } = "";
    public long ArchiveBytes { get; init; }
    public int FileCount { get; init; }
    public string DriveFileId { get; init; } = "";
    public string Error { get; init; } = "";

    public string SizeText => ArchiveBytes >= 1024 * 1024
        ? $"{ArchiveBytes / (1024.0 * 1024.0):F1} MB"
        : ArchiveBytes > 0 ? $"{ArchiveBytes / 1024.0:F0} KB" : "-";

    public string StartedText => Format(StartedAt);
    public string FinishedText => Format(string.IsNullOrWhiteSpace(FinishedAt) ? StartedAt : FinishedAt);

    private static string Format(string value) => !string.IsNullOrWhiteSpace(value)
        ? (DateTime.TryParse(value, out var dt) ? dt.ToLocalTime().ToString("g") : value)
        : "-";
}

public sealed class SchedulerActivityResponse
{
    public bool SchedulerAlive { get; init; }
    public List<WorkerTask> Tasks { get; init; } = new();
    public List<WorkerActivityItem> RecentActivity { get; init; } = new();
}
