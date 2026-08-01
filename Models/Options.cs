namespace VoiceAgent.Models;

/// <summary>Configuration for both ElevenLabs endpoints (STT + TTS).</summary>
public sealed class ElevenLabsOptions
{
    public const string SectionName = "ElevenLabs";

    public string ApiKey { get; set; } = "";

    /// <summary>Speech-to-text model. "scribe_v1" is the current ElevenLabs STT model.</summary>
    public string SttModelId { get; set; } = "scribe_v1";

    /// <summary>Text-to-speech model. Turbo keeps latency low enough for conversation.</summary>
    public string TtsModelId { get; set; } = "eleven_turbo_v2_5";

    /// <summary>
    /// Default ElevenLabs voice ("Sarah"). Note that free ElevenLabs plans are refused
    /// (HTTP 402) for shared Voice Library voices such as "Rachel" and "Aria".
    /// </summary>
    public string VoiceId { get; set; } = "EXAVITQu4vr4xnSDxMaL";

    public string OutputFormat { get; set; } = "mp3_44100_128";
}

/// <summary>Configuration for the Groq-hosted LLaMA 3.1 chat completion API.</summary>
public sealed class GroqOptions
{
    public const string SectionName = "Groq";

    public string ApiKey { get; set; } = "";
    public string Model { get; set; } = "llama-3.1-8b-instant";
    public double Temperature { get; set; } = 0.3;
    public int MaxTokens { get; set; } = 300;

    /// <summary>Groq-hosted Whisper model used when the STT provider is "groq".</summary>
    public string SttModel { get; set; } = "whisper-large-v3-turbo";
}

/// <summary>Chooses which provider handles speech in each direction.</summary>
public sealed class SpeechOptions
{
    public const string SectionName = "Speech";

    /// <summary>"groq" (Whisper, free tier) or "elevenlabs".</summary>
    public string SttProvider { get; set; } = "groq";

    /// <summary>"elevenlabs" (best quality, metered) or "browser" (free, no key).</summary>
    public string TtsProvider { get; set; } = "elevenlabs";

    /// <summary>
    /// When ElevenLabs TTS fails at runtime (out of credits, rate limited, restricted
    /// voice), let the browser speak the reply instead of dropping it.
    /// </summary>
    public bool BrowserTtsFallback { get; set; } = true;

    public bool UsesElevenLabsStt =>
        SttProvider.Equals("elevenlabs", StringComparison.OrdinalIgnoreCase);

    public bool UsesBrowserTts =>
        TtsProvider.Equals("browser", StringComparison.OrdinalIgnoreCase);
}

/// <summary>Conversation behaviour knobs.</summary>
public sealed class AgentOptions
{
    public const string SectionName = "Agent";

    /// <summary>How many user+assistant message pairs to keep before trimming the oldest.</summary>
    public int MaxHistoryTurns { get; set; } = 12;
}
