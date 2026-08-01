using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Options;
using VoiceAgent.Models;
using VoiceAgent.Services;

var builder = WebApplication.CreateBuilder(args);

// ---------------------------------------------------------------- configuration
// Keys come from appsettings.json, user-secrets, or the environment variables
// ELEVENLABS_API_KEY / GROQ_API_KEY (which win if set).
builder.Services.Configure<ElevenLabsOptions>(o =>
{
    builder.Configuration.GetSection(ElevenLabsOptions.SectionName).Bind(o);
    var fromEnv = Environment.GetEnvironmentVariable("ELEVENLABS_API_KEY");
    if (!string.IsNullOrWhiteSpace(fromEnv)) o.ApiKey = fromEnv;
});

builder.Services.Configure<GroqOptions>(o =>
{
    builder.Configuration.GetSection(GroqOptions.SectionName).Bind(o);
    var fromEnv = Environment.GetEnvironmentVariable("GROQ_API_KEY");
    if (!string.IsNullOrWhiteSpace(fromEnv)) o.ApiKey = fromEnv;
});

builder.Services.Configure<AgentOptions>(
    builder.Configuration.GetSection(AgentOptions.SectionName));

builder.Services.Configure<SpeechOptions>(
    builder.Configuration.GetSection(SpeechOptions.SectionName));

// Recorded clips are small, but give uploads some headroom.
builder.Services.Configure<FormOptions>(o => o.MultipartBodyLengthLimit = 25 * 1024 * 1024);

// ---------------------------------------------------------------- services
builder.Services.AddSingleton<ProductCatalogService>();
builder.Services.AddSingleton<ConversationStore>();
builder.Services.AddScoped<AgentService>();

builder.Services.AddHttpClient<ElevenLabsSttService>(c => c.Timeout = TimeSpan.FromSeconds(120));
builder.Services.AddHttpClient<GroqSttService>(c => c.Timeout = TimeSpan.FromSeconds(120));
builder.Services.AddHttpClient<ElevenLabsTtsService>(c => c.Timeout = TimeSpan.FromSeconds(120));
builder.Services.AddHttpClient<GroqLlmService>(c => c.Timeout = TimeSpan.FromSeconds(60));

// Resolve the STT provider named in configuration.
builder.Services.AddScoped<ISttService>(sp =>
{
    var speech = sp.GetRequiredService<IOptions<SpeechOptions>>().Value;
    return speech.UsesElevenLabsStt
        ? sp.GetRequiredService<ElevenLabsSttService>()
        : sp.GetRequiredService<GroqSttService>();
});

var app = builder.Build();

// Fail fast at startup if the catalog is missing or malformed.
app.Services.GetRequiredService<ProductCatalogService>();

// Any unhandled failure (missing API key, upstream error) comes back as JSON so the
// browser can show a readable message instead of an HTML error page.
app.UseExceptionHandler(errorApp => errorApp.Run(async context =>
{
    var feature = context.Features.Get<IExceptionHandlerFeature>();
    var logger = context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("VoiceAgent");
    logger.LogError(feature?.Error, "Unhandled error on {Path}", context.Request.Path);

    context.Response.StatusCode = StatusCodes.Status500InternalServerError;
    context.Response.ContentType = "application/json";
    await context.Response.WriteAsJsonAsync(new
    {
        error = feature?.Error.Message ?? "Unexpected server error."
    });
}));

app.UseDefaultFiles();
app.UseStaticFiles();

// ---------------------------------------------------------------- endpoints

// POST /stt : audio bytes in, transcript out.
// Accepts either a multipart form with an "audio" (or "file") part, or a raw audio body.
app.MapPost("/stt", async (HttpRequest request, ISttService stt, CancellationToken ct) =>
{
    Stream audio;
    string fileName = "recording.webm";
    string contentType = request.ContentType ?? "audio/webm";

    if (request.HasFormContentType)
    {
        var form = await request.ReadFormAsync(ct);
        var file = form.Files["audio"] ?? form.Files["file"] ?? form.Files.FirstOrDefault();
        if (file is null || file.Length == 0)
            return Results.BadRequest(new { error = "No audio file was uploaded." });

        audio = file.OpenReadStream();
        fileName = string.IsNullOrWhiteSpace(file.FileName) ? fileName : file.FileName;
        contentType = string.IsNullOrWhiteSpace(file.ContentType) ? "audio/webm" : file.ContentType;
    }
    else
    {
        var buffer = new MemoryStream();
        await request.Body.CopyToAsync(buffer, ct);
        if (buffer.Length == 0)
            return Results.BadRequest(new { error = "Request body contained no audio." });
        buffer.Position = 0;
        audio = buffer;
    }

    await using (audio)
    {
        var text = await stt.TranscribeAsync(audio, fileName, contentType, ct);
        return Results.Ok(new SttResponse(text));
    }
});

// POST /agent : user text in, assistant reply out (with conversation memory).
app.MapPost("/agent", async (AgentRequest body, AgentService agent, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(body.Text))
        return Results.BadRequest(new { error = "Field 'text' is required." });

    var sessionId = string.IsNullOrWhiteSpace(body.SessionId)
        ? Guid.NewGuid().ToString("N")
        : body.SessionId!;

    var reply = await agent.RespondAsync(sessionId, body.Text.Trim(), ct);
    return Results.Ok(new AgentResponse(reply, sessionId));
});

// POST /tts : assistant text in, spoken audio bytes out.
app.MapPost("/tts", async (TtsRequest body, ElevenLabsTtsService tts, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(body.Text))
        return Results.BadRequest(new { error = "Field 'text' is required." });

    var audio = await tts.SynthesizeAsync(body.Text.Trim(), ct);
    return Results.File(audio, tts.AudioContentType);
});

// POST /reset : clears the in-memory history for one session.
app.MapPost("/reset", (AgentRequest body, AgentService agent) =>
{
    if (!string.IsNullOrWhiteSpace(body.SessionId))
        agent.ResetSession(body.SessionId!);
    return Results.Ok(new { ok = true });
});

// GET /config : tells the browser how to speak replies. Fetched once on page load.
app.MapGet("/config", (IOptions<SpeechOptions> speech) => Results.Ok(new
{
    ttsProvider = speech.Value.UsesBrowserTts ? "browser" : "elevenlabs",
    browserTtsFallback = speech.Value.BrowserTtsFallback
}));

// GET /health : quick check that keys are present and the catalog loaded.
app.MapGet("/health", (
    ProductCatalogService catalog,
    IConfiguration config,
    IOptions<SpeechOptions> speech) => Results.Ok(new
{
    status = "ok",
    products = catalog.Catalog.Products.Count,
    sttProvider = speech.Value.UsesElevenLabsStt ? "elevenlabs" : "groq",
    ttsProvider = speech.Value.UsesBrowserTts ? "browser" : "elevenlabs",
    elevenLabsKeyConfigured = !string.IsNullOrWhiteSpace(
        Environment.GetEnvironmentVariable("ELEVENLABS_API_KEY") ?? config["ElevenLabs:ApiKey"]),
    groqKeyConfigured = !string.IsNullOrWhiteSpace(
        Environment.GetEnvironmentVariable("GROQ_API_KEY") ?? config["Groq:ApiKey"])
}));

app.Run();
