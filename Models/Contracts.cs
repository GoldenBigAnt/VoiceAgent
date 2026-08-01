using System.Text.Json.Serialization;

namespace VoiceAgent.Models;

// ---------- HTTP contracts between the browser and this backend ----------

/// <summary>Response of POST /stt.</summary>
public sealed record SttResponse(string Text);

/// <summary>Request body of POST /agent.</summary>
public sealed class AgentRequest
{
    /// <summary>Transcribed user utterance.</summary>
    [JsonPropertyName("text")]
    public string Text { get; set; } = "";

    /// <summary>Opaque conversation id; the browser keeps the same one for the whole session.</summary>
    [JsonPropertyName("sessionId")]
    public string? SessionId { get; set; }
}

/// <summary>Response of POST /agent.</summary>
public sealed record AgentResponse(string Reply, string SessionId);

/// <summary>Request body of POST /tts.</summary>
public sealed class TtsRequest
{
    [JsonPropertyName("text")]
    public string Text { get; set; } = "";
}

// ---------- Internal chat message shape (also the Groq wire shape) ----------

public sealed class ChatMessage
{
    [JsonPropertyName("role")]
    public string Role { get; set; } = "user"; // system | user | assistant

    [JsonPropertyName("content")]
    public string Content { get; set; } = "";

    public static ChatMessage System(string c) => new() { Role = "system", Content = c };
    public static ChatMessage User(string c) => new() { Role = "user", Content = c };
    public static ChatMessage Assistant(string c) => new() { Role = "assistant", Content = c };
}
