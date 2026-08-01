using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Options;
using VoiceAgent.Models;

namespace VoiceAgent.Services;

/// <summary>
/// Wraps the ElevenLabs speech-to-text endpoint. Selected by setting
/// "Speech:SttProvider" to "elevenlabs"; the default is Groq Whisper.
/// </summary>
public sealed class ElevenLabsSttService : ISttService
{
    private const string Endpoint = "https://api.elevenlabs.io/v1/speech-to-text";

    private readonly HttpClient _http;
    private readonly ElevenLabsOptions _options;
    private readonly ILogger<ElevenLabsSttService> _logger;

    public ElevenLabsSttService(
        HttpClient http,
        IOptions<ElevenLabsOptions> options,
        ILogger<ElevenLabsSttService> logger)
    {
        _http = http;
        _options = options.Value;
        _logger = logger;
    }

    /// <summary>Transcribes recorded audio and returns the recognised text.</summary>
    public async Task<string> TranscribeAsync(
        Stream audio,
        string fileName,
        string contentType,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(_options.ApiKey))
            throw new InvalidOperationException("ElevenLabs API key is not configured.");

        using var form = new MultipartFormDataContent();

        var fileContent = new StreamContent(audio);
        fileContent.Headers.ContentType = MediaTypeHeaderValue.Parse(
            string.IsNullOrWhiteSpace(contentType) ? "application/octet-stream" : contentType);
        form.Add(fileContent, "file", fileName);
        form.Add(new StringContent(_options.SttModelId), "model_id");

        using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint) { Content = form };
        request.Headers.Add("xi-api-key", _options.ApiKey);

        using var response = await _http.SendAsync(request, ct);
        var body = await response.Content.ReadAsStringAsync(ct);

        if (!response.IsSuccessStatusCode)
        {
            _logger.LogError("ElevenLabs STT failed ({Status}): {Body}", (int)response.StatusCode, body);
            throw new HttpRequestException($"ElevenLabs STT failed with status {(int)response.StatusCode}.");
        }

        using var doc = JsonDocument.Parse(body);
        var text = doc.RootElement.TryGetProperty("text", out var textProp)
            ? textProp.GetString() ?? ""
            : "";

        return text.Trim();
    }
}
