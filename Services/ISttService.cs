namespace VoiceAgent.Services;

/// <summary>
/// Speech-to-text provider. Two implementations ship with the project and the active one
/// is picked by the "Speech:SttProvider" setting.
/// </summary>
public interface ISttService
{
    /// <summary>Transcribes recorded audio and returns the recognised text.</summary>
    Task<string> TranscribeAsync(
        Stream audio,
        string fileName,
        string contentType,
        CancellationToken ct = default);
}
