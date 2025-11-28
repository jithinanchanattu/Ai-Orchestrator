using Microsoft.Agents.AI;
using YourApp.Orchestrator.Memory;
using YourApp.Orchestrator.Prompts;
using YourApp.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace YourApp.Orchestrator.Agents;

/// <summary>
/// Abstract base class for all ticket processing agents.
/// Provides common functionality: caching, memory, retry logic.
/// </summary>
public abstract class BaseTicketAgent
{
    protected readonly AiModelService AiService;
    protected readonly PromptRegistry Prompts;
    protected readonly IMemoryStore Redis;
    protected readonly ICosmosStore Cosmos;
    protected readonly IConfiguration Config;
    protected readonly ILogger Logger;

    protected BaseTicketAgent(
        AiModelService aiService,
        PromptRegistry prompts,
        IMemoryStore redis,
        ICosmosStore cosmos,
        IConfiguration config,
        ILogger logger)
    {
        AiService = aiService;
        Prompts = prompts;
        Redis = redis;
        Cosmos = cosmos;
        Config = config;
        Logger = logger;
    }

    /// <summary>
    /// Get agent name for logging and cache keys.
    /// </summary>
    protected abstract string AgentName { get; }

    /// <summary>
    /// Get cache TTL in minutes from config.
    /// </summary>
    protected abstract int CacheTTLMinutes { get; }

    /// <summary>
    /// Try to get cached result from Redis.
    /// </summary>
    protected async Task<T?> GetCachedResultAsync<T>(string ticketId) where T : class
    {
        var cacheKey = $"{AgentName}:{ticketId}";
        return await Redis.GetAsync<T>(cacheKey);
    }

    /// <summary>
    /// Store result in both Redis (short-term) and Cosmos (long-term).
    /// </summary>
    protected async Task PersistResultAsync<T>(string ticketId, T result) where T : class
    {
        var cacheKey = $"{AgentName}:{ticketId}";
        var ttl = TimeSpan.FromMinutes(CacheTTLMinutes);

        // Redis (fast, short-term)
        await Redis.SetAsync(cacheKey, result, ttl);

        // Cosmos (durable, long-term)
        var document = new AgentMemoryDocument<T>
        {
            Id = Guid.NewGuid().ToString(),
            Agent = AgentName,
            PartitionKey = ticketId,
            Payload = result,
            CreatedAt = DateTime.UtcNow,
            ExpiresAt = DateTime.UtcNow.AddDays(90) // Long-term retention
        };

        await Cosmos.UpsertAgentMemoryAsync(document);

        Logger.LogDebug(
            "Persisted {AgentName} result for ticket {TicketId} (Redis TTL: {TTL}min)",
            AgentName,
            ticketId,
            CacheTTLMinutes);
    }

    /// <summary>
    /// Retry wrapper for AI operations with exponential backoff.
    /// </summary>
    protected async Task<T> ExecuteWithRetryAsync<T>(
        Func<Task<T>> operation,
        CancellationToken cancellationToken = default)
    {
        var maxRetries = Config.GetValue("AgentSettings:MaxRetries", 3);
        var retryDelayMs = Config.GetValue("AgentSettings:RetryDelayMs", 1000);

        for (int attempt = 1; attempt <= maxRetries; attempt++)
        {
            try
            {
                return await operation();
            }
            catch (Exception ex) when (attempt < maxRetries)
            {
                var delay = retryDelayMs * Math.Pow(2, attempt - 1); // Exponential backoff
                
                Logger.LogWarning(
                    ex,
                    "{AgentName} attempt {Attempt}/{MaxRetries} failed. Retrying in {Delay}ms",
                    AgentName,
                    attempt,
                    maxRetries,
                    delay);

                await Task.Delay((int)delay, cancellationToken);
            }
        }

        // Final attempt (will throw if fails)
        return await operation();
    }

    /// <summary>
    /// Load prompt template and replace variables.
    /// </summary>
    protected string BuildPrompt(string templateName, Dictionary<string, string> variables)
    {
        var template = Prompts.Load(templateName);

        foreach (var (key, value) in variables)
        {
            template = template.Replace($"{{{key}}}", value);
        }

        return template;
    }
}