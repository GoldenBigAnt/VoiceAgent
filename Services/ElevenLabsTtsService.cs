using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using VoiceAgent.Models;

namespace VoiceAgent.Services;

/// <summary>Wraps the ElevenLabs text-to-speech endpoint.</summary>
public sealed class ElevenLabsTtsService
{
    private readonly HttpClient _http;
    private readonly ElevenLabsOptions _options;
    private readonly ILogger<ElevenLabsTtsService> _logger;

    public ElevenLabsTtsService(
        HttpClient http,
        IOptions<ElevenLabsOptions> options,
        ILogger<ElevenLabsTtsService> logger)
    {
        _http = http;
        _options = options.Value;
        _logger = logger;
    }

    /// <summary>Content type of the audio returned by <see cref="SynthesizeAsync"/>.</summary>
    public string AudioContentType =>
        _options.OutputFormat.StartsWith("mp3", StringComparison.OrdinalIgnoreCase) ? "audio/mpeg" :
        _options.OutputFormat.StartsWith("opus", StringComparison.OrdinalIgnoreCase) ? "audio/ogg" :
        "audio/wav";

    /// <summary>Renders text to speech and returns the raw audio bytes.</summary>
    public async Task<byte[]> SynthesizeAsync(string text, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(_options.ApiKey))
            throw new InvalidOperationException("ElevenLabs API key is not configured.");

        var url = $"https://api.elevenlabs.io/v1/text-to-speech/{_options.VoiceId}" +
                  $"?output_format={Uri.EscapeDataString(_options.OutputFormat)}";

        var payload = new
        {
            text,
            model_id = _options.TtsModelId,
            voice_settings = new
            {
                stability = 0.45,
                similarity_boost = 0.75,
                speed = 1.0
            }
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };
        request.Headers.Add("xi-api-key", _options.ApiKey);

        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);

        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            _logger.LogError("ElevenLabs TTS failed ({Status}): {Body}", (int)response.StatusCode, body);
            throw new HttpRequestException($"ElevenLabs TTS failed with status {(int)response.StatusCode}.");
        }

        return await response.Content.ReadAsByteArrayAsync(ct);
    }
}
