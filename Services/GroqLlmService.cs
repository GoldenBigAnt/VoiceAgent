using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using VoiceAgent.Models;

namespace VoiceAgent.Services;

/// <summary>Wraps the Groq chat-completions API (OpenAI compatible) running LLaMA 3.1.</summary>
public sealed class GroqLlmService
{
    private const string Endpoint = "https://api.groq.com/openai/v1/chat/completions";

    private readonly HttpClient _http;
    private readonly GroqOptions _options;
    private readonly ILogger<GroqLlmService> _logger;

    public GroqLlmService(HttpClient http, IOptions<GroqOptions> options, ILogger<GroqLlmService> logger)
    {
        _http = http;
        _options = options.Value;
        _logger = logger;
    }

    /// <summary>Sends the full message list (system + history + newest user turn) and returns the reply text.</summary>
    public async Task<string> CompleteAsync(IReadOnlyList<ChatMessage> messages, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(_options.ApiKey))
            throw new InvalidOperationException("Groq API key is not configured.");

        var payload = new
        {
            model = _options.Model,
            messages,
            temperature = _options.Temperature,
            max_tokens = _options.MaxTokens
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.ApiKey);

        using var response = await _http.SendAsync(request, ct);
        var body = await response.Content.ReadAsStringAsync(ct);

        if (!response.IsSuccessStatusCode)
        {
            _logger.LogError("Groq completion failed ({Status}): {Body}", (int)response.StatusCode, body);
            throw new HttpRequestException($"Groq completion failed with status {(int)response.StatusCode}.");
        }

        using var doc = JsonDocument.Parse(body);
        var content = doc.RootElement
            .GetProperty("choices")[0]
            .GetProperty("message")
            .GetProperty("content")
            .GetString() ?? "";

        return content.Trim();
    }
}
