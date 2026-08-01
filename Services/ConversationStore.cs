using System.Collections.Concurrent;
using VoiceAgent.Models;

namespace VoiceAgent.Services;

/// <summary>
/// In-memory conversation history keyed by session id. Registered as a singleton, so
/// history survives across requests but is lost when the process restarts — which is all
/// this demo needs.
/// </summary>
public sealed class ConversationStore
{
    private readonly ConcurrentDictionary<string, List<ChatMessage>> _sessions = new();

    public List<ChatMessage> GetOrCreate(string sessionId) =>
        _sessions.GetOrAdd(sessionId, _ => new List<ChatMessage>());

    public void Reset(string sessionId) => _sessions.TryRemove(sessionId, out _);

    /// <summary>Keeps only the most recent <paramref name="maxTurns"/> user+assistant pairs.</summary>
    public static void Trim(List<ChatMessage> history, int maxTurns)
    {
        var maxMessages = Math.Max(2, maxTurns * 2);
        if (history.Count <= maxMessages) return;
        history.RemoveRange(0, history.Count - maxMessages);
    }
}
