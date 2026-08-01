using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Options;
using VoiceAgent.Models;

namespace VoiceAgent.Services;

/// <summary>
/// Speech-to-text through Groq-hosted Whisper. Uses the same Groq API key as the LLM and
/// has a far more generous free tier than ElevenLabs STT, so it is the default provider.
/// The endpoint is OpenAI compatible.
/// </summary>
public sealed class GroqSttService : ISttService
{
    private const string Endpoint = "https://api.groq.com/openai/v1/audio/transcriptions";

    private readonly HttpClient _http;
    private readonly GroqOptions _options;
    private readonly ILogger<GroqSttService> _logger;

    public GroqSttService(HttpClient http, IOptions<GroqOptions> options, ILogger<GroqSttService> logger)
    {
        _http = http;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<string> TranscribeAsync(
        Stream audio,
        string fileName,
        string contentType,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(_options.ApiKey))
            throw new InvalidOperationException("Groq API key is not configured.");

        using var form = new MultipartFormDataContent();

        var fileContent = new StreamContent(audio);
        fileContent.Headers.ContentType = MediaTypeHeaderValue.Parse(
            string.IsNullOrWhiteSpace(contentType) ? "application/octet-stream" : contentType);
        form.Add(fileContent, "file", fileName);
        form.Add(new StringContent(_options.SttModel), "model");
        form.Add(new StringContent("json"), "response_format");

        using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint) { Content = form };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.ApiKey);

        using var response = await _http.SendAsync(request, ct);
        var body = await response.Content.ReadAsStringAsync(ct);

        if (!response.IsSuccessStatusCode)
        {
            _logger.LogError("Groq STT failed ({Status}): {Body}", (int)response.StatusCode, body);
            throw new HttpRequestException($"Groq speech recognition failed with status {(int)response.StatusCode}.");
        }

        using var doc = JsonDocument.Parse(body);
        var text = doc.RootElement.TryGetProperty("text", out var textProp)
            ? textProp.GetString() ?? ""
            : "";

        return text.Trim();
    }
}
