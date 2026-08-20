using System;
using System.Collections.Generic;
using System.Linq;

namespace CaraChat.Shell;

/// <summary>
/// The object the user is currently looking at, addressed by stable identifier.
///
/// Two rules give this its safety properties, and both are enforced here rather
/// than left to call sites:
///
///   1. <b>Identifiers only cross the wire.</b> <see cref="Label"/> exists for
///      the on-screen chip and is never serialized. Career Agent re-reads the
///      row itself, so the client cannot describe an object into being, and a
///      poisoned job title cannot travel to the model as trusted context on this
///      path.
///   2. <b>Focus is a subject, not an authority.</b> It supplies a default
///      referent for a question the user could have asked by name. It never
///      authorises an action, and it never changes the confirmation policy for
///      one.
/// </summary>
public sealed record FocusContext(string Kind, string Id, string Label)
{
    /// <summary>The closed set Career Agent will resolve. Anything else is refused.</summary>
    public static readonly IReadOnlyList<string> Kinds = new[]
    {
        "job", "claim", "application", "source", "draft", "report", "preference",
    };

    public static FocusContext? ForJob(int jobId, string company, string title)
        => jobId <= 0 ? null : new FocusContext("job", jobId.ToString(), Describe(company, title));

    public static FocusContext? ForClaim(int claimId, string label)
        => claimId <= 0 ? null : new FocusContext("claim", claimId.ToString(), label);

    public static FocusContext? ForSource(string sourceKey, string label)
        => string.IsNullOrWhiteSpace(sourceKey) ? null : new FocusContext("source", sourceKey, label);

    public bool IsValid =>
        !string.IsNullOrWhiteSpace(Id) && Kinds.Contains(Kind, StringComparer.Ordinal);

    /// <summary>
    /// Exactly what is sent to Career Agent: kind and id. No label, no rendered
    /// text, no posting body.
    /// </summary>
    public object ToRequestPayload() => new { kind = Kind, id = Id };

    public string ChipText => string.IsNullOrWhiteSpace(Label) ? $"{Kind} {Id}" : Label;

    private static string Describe(string company, string title)
    {
        company = (company ?? "").Trim();
        title = (title ?? "").Trim();
        if (company.Length == 0 && title.Length == 0) return "";
        if (company.Length == 0) return title;
        if (title.Length == 0) return company;
        return $"{company} — {title}";
    }
}
