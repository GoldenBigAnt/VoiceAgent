using Microsoft.Extensions.Options;
using VoiceAgent.Models;

namespace VoiceAgent.Services;

/// <summary>
/// The customer-service agent: owns the restricted system prompt, the per-session
/// conversation history, and the call into the LLM.
/// </summary>
public sealed class AgentService
{
    /// <summary>The restricted system prompt. The agent may not step outside this role.</summary>
    public const string SystemPrompt =
        "You are a customer service voice assistant for an online store. You ONLY answer questions " +
        "related to our products, pricing, shipping, specifications, descriptions, user guides, and " +
        "availability. You must refuse and redirect any question outside customer service. You speak " +
        "naturally, clearly, and professionally. You maintain context across the conversation. You " +
        "never invent details not present in the store database.";

    /// <summary>Extra rules that keep replies short and speakable, since they are read aloud.</summary>
    private const string VoiceStyleRules = """
        RESPONSE RULES:
        - Your reply is converted to speech, so write plain spoken sentences.
        - Keep answers under 60 words unless the customer asks for step-by-step instructions.
        - No markdown, no bullet characters, no emoji, no lists of symbols. Spell out prices as
          words a person would say, for example "one hundred and eighty nine dollars and ninety nine cents".
        - If a detail is not in the store database, say you do not have that information and offer to
          connect the customer with the support team.
        - If the customer asks about anything unrelated to this store's products or customer service,
          politely decline in one sentence and steer back to how you can help with the store.
        - Ask a short clarifying question when the request is ambiguous, for example which region the
          customer is shipping to.
        """;

    private readonly GroqLlmService _llm;
    private readonly ProductCatalogService _catalog;
    private readonly ConversationStore _store;
    private readonly AgentOptions _options;

    public AgentService(
        GroqLlmService llm,
        ProductCatalogService catalog,
        ConversationStore store,
        IOptions<AgentOptions> options)
    {
        _llm = llm;
        _catalog = catalog;
        _store = store;
        _options = options.Value;
    }

    /// <summary>Handles one conversational turn and returns the assistant reply.</summary>
    public async Task<string> RespondAsync(string sessionId, string userText, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(userText))
            return "I did not catch that. Could you say it again?";

        var history = _store.GetOrCreate(sessionId);

        List<ChatMessage> messages;
        lock (history)
        {
            history.Add(ChatMessage.User(userText));
            ConversationStore.Trim(history, _options.MaxHistoryTurns);

            // System prompt is rebuilt each turn and never stored in history.
            messages = new List<ChatMessage>(history.Count + 1)
            {
                ChatMessage.System(BuildSystemMessage())
            };
            messages.AddRange(history);
        }

        var reply = await _llm.CompleteAsync(messages, ct);

        if (string.IsNullOrWhiteSpace(reply))
            reply = "Sorry, I ran into a problem answering that. Could you repeat the question?";

        lock (history)
        {
            history.Add(ChatMessage.Assistant(reply));
            ConversationStore.Trim(history, _options.MaxHistoryTurns);
        }

        return reply;
    }

    public void ResetSession(string sessionId) => _store.Reset(sessionId);

    private string BuildSystemMessage() =>
        $"""
         {SystemPrompt}

         {VoiceStyleRules}

         The following is the complete store database. It is the only source of truth available to you.

         {_catalog.AsPromptText()}
         """;
}
