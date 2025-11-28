using Azure;
using Azure.AI.OpenAI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace YourApp.Services;

/// <summary>
/// Wrapper service for Azure OpenAI operations.
/// Provides simplified chat and embedding APIs for agents.
/// Uses MSI (DefaultAzureCredential) - no API keys.
/// </summary>
public sealed class AiModelService
{
    private readonly OpenAIClient _client;
    private readonly IConfiguration _config;
    private readonly ILogger<AiModelService> _logger;

    private string ChatModel => _config["AzureOpenAI:ChatModel"] ?? "gpt-4o-mini";
    private string EmbeddingModel => _config["AzureOpenAI:EmbeddingModel"] ?? "text-embedding-3-large";
    private int MaxTokens => _config.GetValue("AzureOpenAI:MaxTokens", 4000);
    private float Temperature => _config.GetValue<float>("AzureOpenAI:Temperature", 0.7f);

    public AiModelService(
        OpenAIClient client,
        IConfiguration config,
        ILogger<AiModelService> logger)
    {
        _client = client;
        _config = config;
        _logger = logger;
    }

    /// <summary>
    /// Simple chat completion (system + user message).
    /// Returns the assistant's response text.
    /// </summary>
    public async Task<string> ChatAsync(
        string systemPrompt,
        string userPrompt,
        CancellationToken cancellationToken = default)
    {
        var options = new ChatCompletionsOptions
        {
            DeploymentName = ChatModel,
            Messages =
            {
                new ChatRequestSystemMessage(systemPrompt),
                new ChatRequestUserMessage(userPrompt)
            },
            MaxTokens = MaxTokens,
            Temperature = Temperature
        };

        _logger.LogDebug(
            "Sending chat completion request (Model: {Model}, MaxTokens: {MaxTokens})",
            ChatModel,
            MaxTokens);

        var response = await _client.GetChatCompletionsAsync(options, cancellationToken);

        var assistantMessage = response.Value.Choices[0].Message.Content;

        _logger.LogDebug(
            "Received chat completion (Tokens: {PromptTokens} prompt + {CompletionTokens} completion = {TotalTokens} total)",
            response.Value.Usage.PromptTokens,
            response.Value.Usage.CompletionTokens,
            response.Value.Usage.TotalTokens);

        return assistantMessage ?? string.Empty;
    }

    /// <summary>
    /// Chat completion with custom options and multiple messages.
    /// </summary>
    public async Task<ChatCompletions> ChatAdvancedAsync(
        List<ChatRequestMessage> messages,
        int? maxTokens = null,
        float? temperature = null,
        CancellationToken cancellationToken = default)
    {
        var options = new ChatCompletionsOptions
        {
            DeploymentName = ChatModel,
            MaxTokens = maxTokens ?? MaxTokens,
            Temperature = temperature ?? Temperature
        };

        foreach (var message in messages)
        {
            options.Messages.Add(message);
        }

        _logger.LogDebug(
            "Sending advanced chat completion (Messages: {Count}, Model: {Model})",
            messages.Count,
            ChatModel);

        var response = await _client.GetChatCompletionsAsync(options, cancellationToken);

        return response.Value;
    }

    /// <summary>
    /// Generate embeddings for text (used for semantic search).
    /// </summary>
    public async Task<float[]> GetEmbeddingAsync(
        string text,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            throw new ArgumentException("Text cannot be empty", nameof(text));
        }

        // Truncate if too long (embedding models have token limits)
        if (text.Length > 8000)
        {
            _logger.LogWarning("Text too long ({Length} chars), truncating to 8000", text.Length);
            text = text.Substring(0, 8000);
        }

        var options = new EmbeddingsOptions(EmbeddingModel, new[] { text });

        _logger.LogDebug(
            "Generating embedding (Model: {Model}, TextLength: {Length})",
            EmbeddingModel,
            text.Length);

        var response = await _client.GetEmbeddingsAsync(options, cancellationToken);

        var embedding = response.Value.Data[0].Embedding.ToArray();

        _logger.LogDebug(
            "Generated embedding (Dimensions: {Dimensions}, Tokens: {Tokens})",
            embedding.Length,
            response.Value.Usage.TotalTokens);

        return embedding;
    }

    /// <summary>
    /// Generate embeddings for multiple texts in batch.
    /// </summary>
    public async Task<List<float[]>> GetEmbeddingsBatchAsync(
        List<string> texts,
        CancellationToken cancellationToken = default)
    {
        if (!texts.Any())
        {
            return new List<float[]>();
        }

        // Truncate each text
        var truncatedTexts = texts
            .Select(t => t.Length > 8000 ? t.Substring(0, 8000) : t)
            .ToList();

        var options = new EmbeddingsOptions(EmbeddingModel, truncatedTexts);

        _logger.LogDebug(
            "Generating embeddings batch (Model: {Model}, Count: {Count})",
            EmbeddingModel,
            texts.Count);

        var response = await _client.GetEmbeddingsAsync(options, cancellationToken);

        var embeddings = response.Value.Data
            .Select(d => d.Embedding.ToArray())
            .ToList();

        _logger.LogDebug(
            "Generated {Count} embeddings (Total tokens: {Tokens})",
            embeddings.Count,
            response.Value.Usage.TotalTokens);

        return embeddings;
    }

    /// <summary>
    /// Chat with function calling support (for tool use).
    /// </summary>
    public async Task<ChatCompletions> ChatWithFunctionsAsync(
        List<ChatRequestMessage> messages,
        List<FunctionDefinition> functions,
        CancellationToken cancellationToken = default)
    {
        var options = new ChatCompletionsOptions
        {
            DeploymentName = ChatModel,
            MaxTokens = MaxTokens,
            Temperature = Temperature
        };

        foreach (var message in messages)
        {
            options.Messages.Add(message);
        }

        foreach (var function in functions)
        {
            options.Tools.Add(new ChatCompletionsFunctionToolDefinition(function));
        }

        _logger.LogDebug(
            "Sending chat with functions (Functions: {Count}, Messages: {Messages})",
            functions.Count,
            messages.Count);

        var response = await _client.GetChatCompletionsAsync(options, cancellationToken);

        return response.Value;
    }
}