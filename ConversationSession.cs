using System;

namespace CaraChat;

/// <summary>
/// Tracks the server thread and fallback session identity for one visible
/// conversation. Starting a new chat rotates both sides of that boundary.
/// </summary>
public sealed class ConversationSession
{
    public string? CurrentThreadId { get; private set; }
    public string SessionId { get; private set; } = NewSessionId();

    public void AcceptThread(string threadId)
    {
        if (string.IsNullOrWhiteSpace(threadId))
            throw new ArgumentException("A server thread id is required.", nameof(threadId));
        CurrentThreadId = threadId;
    }

    public void BeginNewChat()
    {
        CurrentThreadId = null;
        SessionId = NewSessionId();
    }

    private static string NewSessionId() => $"desktop:{Guid.NewGuid():N}";
}
