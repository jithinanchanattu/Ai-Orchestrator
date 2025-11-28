using Microsoft.Azure.Cosmos;
using Microsoft.Azure.Cosmos.Linq;
using YourApp.Orchestrator.Models;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace YourApp.Orchestrator.Memory;

/// <summary>
/// Cosmos DB-based implementation of long-term memory storage.
/// Provides durable, queryable storage for agent results with automatic container creation.
/// </summary>
public sealed class CosmosStore : ICosmosStore
{
    private readonly CosmosClient _cosmosClient;
    private readonly IConfiguration _config;
    private readonly ILogger<CosmosStore> _logger;

    private string DatabaseName => _config["Cosmos:Database"] ?? "ai_memory";
    private string ContainerPrefix => _config["Cosmos:ContainerPrefix"] ?? "agent_";

    public CosmosStore(
        CosmosClient cosmosClient,
        IConfiguration config,
        ILogger<CosmosStore> logger)
    {
        _cosmosClient = cosmosClient;
        _config = config;
        _logger = logger;
    }

    public async Task<AgentMemoryDocument<T>> UpsertAgentMemoryAsync<T>(
        AgentMemoryDocument<T> document) where T : class
    {
        try
        {
            var container = await GetOrCreateContainerAsync(document.Agent);

            var response = await container.UpsertItemAsync(
                document,
                new PartitionKey(document.PartitionKey));

            _logger.LogDebug(
                "Upserted agent memory: {Agent}/{Id} (RU: {RU})",
                document.Agent,
                document.Id,
                response.RequestCharge);

            return response.Resource;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to upsert agent memory: {Agent}/{Id}", document.Agent, document.Id);
            throw;
        }
    }

    public async Task<AgentMemoryDocument<T>?> GetAgentMemoryAsync<T>(
        string agentName,
        string partitionKey) where T : class
    {
        try
        {
            var container = await GetOrCreateContainerAsync(agentName);

            var query = container.GetItemLinqQueryable<AgentMemoryDocument<T>>()
                .Where(d => d.PartitionKey == partitionKey)
                .OrderByDescending(d => d.CreatedAt)
                .Take(1);

            using var iterator = query.ToFeedIterator();
            
            if (iterator.HasMoreResults)
            {
                var response = await iterator.ReadNextAsync();
                var document = response.FirstOrDefault();

                if (document != null)
                {
                    _logger.LogDebug("Retrieved agent memory: {Agent}/{PartitionKey}", agentName, partitionKey);
                }

                return document;
            }

            _logger.LogDebug("No agent memory found: {Agent}/{PartitionKey}", agentName, partitionKey);
            return null;
        }
        catch (CosmosException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            _logger.LogDebug("Agent memory not found: {Agent}/{PartitionKey}", agentName, partitionKey);
            return null;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to get agent memory: {Agent}/{PartitionKey}", agentName, partitionKey);
            return null;
        }
    }

    public async Task<List<AgentMemoryDocument<T>>> GetAgentMemoryHistoryAsync<T>(
        string agentName,
        string partitionKey,
        int maxVersions = 10) where T : class
    {
        try
        {
            var container = await GetOrCreateContainerAsync(agentName);

            var query = container.GetItemLinqQueryable<AgentMemoryDocument<T>>()
                .Where(d => d.PartitionKey == partitionKey)
                .OrderByDescending(d => d.Version)
                .Take(maxVersions);

            var results = new List<AgentMemoryDocument<T>>();

            using var iterator = query.ToFeedIterator();
            
            while (iterator.HasMoreResults)
            {
                var response = await iterator.ReadNextAsync();
                results.AddRange(response);
            }

            _logger.LogDebug(
                "Retrieved {Count} versions of agent memory: {Agent}/{PartitionKey}",
                results.Count,
                agentName,
                partitionKey);

            return results;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to get agent memory history: {Agent}/{PartitionKey}", agentName, partitionKey);
            return new List<AgentMemoryDocument<T>>();
        }
    }

    public async Task<List<AgentMemoryDocument<T>>> QueryAgentMemoriesAsync<T>(
        string agentName,
        DateTime? fromDate = null,
        DateTime? toDate = null,
        int maxResults = 100) where T : class
    {
        try
        {
            var container = await GetOrCreateContainerAsync(agentName);

            var query = container.GetItemLinqQueryable<AgentMemoryDocument<T>>();

            if (fromDate.HasValue)
            {
                query = query.Where(d => d.CreatedAt >= fromDate.Value);
            }

            if (toDate.HasValue)
            {
                query = query.Where(d => d.CreatedAt <= toDate.Value);
            }

            query = query.OrderByDescending(d => d.CreatedAt).Take(maxResults);

            var results = new List<AgentMemoryDocument<T>>();

            using var iterator = query.ToFeedIterator();
            
            while (iterator.HasMoreResults)
            {
                var response = await iterator.ReadNextAsync();
                results.AddRange(response);
            }

            _logger.LogDebug(
                "Queried {Count} agent memories: {Agent} (From: {FromDate}, To: {ToDate})",
                results.Count,
                agentName,
                fromDate,
                toDate);

            return results;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to query agent memories: {Agent}", agentName);
            return new List<AgentMemoryDocument<T>>();
        }
    }

    public async Task<bool> DeleteAgentMemoryAsync(
        string agentName,
        string id,
        string partitionKey)
    {
        try
        {
            var container = await GetOrCreateContainerAsync(agentName);

            await container.DeleteItemAsync<AgentMemoryDocument<object>>(
                id,
                new PartitionKey(partitionKey));

            _logger.LogInformation("Deleted agent memory: {Agent}/{Id}", agentName, id);
            return true;
        }
        catch (CosmosException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            _logger.LogWarning("Agent memory not found for deletion: {Agent}/{Id}", agentName, id);
            return false;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to delete agent memory: {Agent}/{Id}", agentName, id);
            return false;
        }
    }

    public async Task<MemoryStatistics> GetAgentStatisticsAsync(string agentName)
    {
        try
        {
            var container = await GetOrCreateContainerAsync(agentName);

            var query = container.GetItemLinqQueryable<AgentMemoryDocument<object>>();

            var documents = new List<AgentMemoryDocument<object>>();

            using var iterator = query.ToFeedIterator();
            
            while (iterator.HasMoreResults)
            {
                var response = await iterator.ReadNextAsync();
                documents.AddRange(response);
            }

            var stats = new MemoryStatistics
            {
                AgentName = agentName,
                TotalDocuments = documents.Count,
                OldestDocument = documents.Any() ? documents.Min(d => d.CreatedAt) : null,
                NewestDocument = documents.Any() ? documents.Max(d => d.CreatedAt) : null
            };

            _logger.LogDebug(
                "Agent statistics: {Agent} - {Count} documents",
                agentName,
                stats.TotalDocuments);

            return stats;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to get agent statistics: {Agent}", agentName);
            return new MemoryStatistics { AgentName = agentName };
        }
    }

    private async Task<Container> GetOrCreateContainerAsync(string agentName)
    {
        var containerName = $"{ContainerPrefix}{agentName}";

        try
        {
            var database = _cosmosClient.GetDatabase(DatabaseName);

            // Try to get existing container
            var container = database.GetContainer(containerName);
            
            // Verify it exists
            await container.ReadContainerAsync();
            
            return container;
        }
        catch (CosmosException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            // Container doesn't exist, create it
            _logger.LogInformation("Creating Cosmos container: {ContainerName}", containerName);

            var database = await _cosmosClient.CreateDatabaseIfNotExistsAsync(DatabaseName);

            var containerProperties = new ContainerProperties
            {
                Id = containerName,
                PartitionKeyPath = "/PartitionKey",
                DefaultTimeToLive = -1 // Enable TTL but don't set default
            };

            var containerResponse = await database.Database.CreateContainerIfNotExistsAsync(
                containerProperties,
                throughput: _config.GetValue("Cosmos:Throughput", 400));

            _logger.LogInformation(
                "Created Cosmos container: {ContainerName} (RU: {RU})",
                containerName,
                containerResponse.RequestCharge);

            return containerResponse.Container;
        }
    }
}