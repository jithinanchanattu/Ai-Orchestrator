using Azure;
using Azure.Search.Documents;
using Azure.Search.Documents.Models;
using YourApp.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace YourApp.Services;

/// <summary>
/// Internal Cognitive Search service (raw access).
/// Provides semantic/vector search capabilities.
/// This service is NOT exposed to agents directly - only via SearchTool.
/// </summary>
public sealed class CognitiveSearchService
{
    private readonly SearchClient _searchClient;
    private readonly AiModelService _aiService;
    private readonly IConfiguration _config;
    private readonly ILogger<CognitiveSearchService> _logger;

    public CognitiveSearchService(
        SearchClient searchClient,
        AiModelService aiService,
        IConfiguration config,
        ILogger<CognitiveSearchService> logger)
    {
        _searchClient = searchClient;
        _aiService = aiService;
        _config = config;
        _logger = logger;
    }

    /// <summary>
    /// Search for macros using hybrid search (keyword + semantic).
    /// </summary>
    public async Task<List<MacroSearchResult>> SearchMacrosAsync(
        string query,
        int maxResults = 5,
        CancellationToken cancellationToken = default)
    {
        _logger.LogDebug("Searching macros: {Query} (MaxResults: {MaxResults})", query, maxResults);

        try
        {
            // Generate query embedding for vector search
            var queryEmbedding = await _aiService.GetEmbeddingAsync(query, cancellationToken);

            // Hybrid search: keyword + vector
            var searchOptions = new SearchOptions
            {
                Size = maxResults,
                Select = { "macro_id", "title", "content", "category", "tags" },
                QueryType = SearchQueryType.Semantic,
                SemanticSearch = new()
                {
                    SemanticConfigurationName = "default"
                }
            };

            // Add vector search
            var vectorQuery = new VectorizedQuery(queryEmbedding.ToArray())
            {
                KNearestNeighborsCount = maxResults,
                Fields = { "content_vector" }
            };

            searchOptions.VectorSearch = new()
            {
                Queries = { vectorQuery }
            };

            var response = await _searchClient.SearchAsync<SearchDocument>(
                query,
                searchOptions,
                cancellationToken);

            var results = new List<MacroSearchResult>();

            await foreach (var result in response.Value.GetResultsAsync())
            {
                results.Add(new MacroSearchResult
                {
                    MacroId = result.Document.GetString("macro_id"),
                    Title = result.Document.GetString("title"),
                    Content = result.Document.GetString("content"),
                    Score = result.Score ?? 0.0,
                    Category = result.Document.ContainsKey("category")
                        ? result.Document.GetString("category")
                        : null,
                    Tags = result.Document.ContainsKey("tags")
                        ? result.Document.GetValue<string[]>("tags").ToList()
                        : null
                });
            }

            _logger.LogInformation("Found {Count} macro results", results.Count);

            return results;
        }
        catch (RequestFailedException ex)
        {
            _logger.LogError(ex, "Search request failed");
            return new List<MacroSearchResult>();
        }
    }

    /// <summary>
    /// Search knowledge base articles.
    /// </summary>
    public async Task<List<ArticleSearchResult>> SearchArticlesAsync(
        string query,
        int maxResults = 5,
        CancellationToken cancellationToken = default)
    {
        _logger.LogDebug("Searching articles: {Query}", query);

        try
        {
            var queryEmbedding = await _aiService.GetEmbeddingAsync(query, cancellationToken);

            var searchOptions = new SearchOptions
            {
                Size = maxResults,
                Select = { "article_id", "title", "summary", "url" }
            };

            var vectorQuery = new VectorizedQuery(queryEmbedding.ToArray())
            {
                KNearestNeighborsCount = maxResults,
                Fields = { "content_vector" }
            };

            searchOptions.VectorSearch = new()
            {
                Queries = { vectorQuery }
            };

            var response = await _searchClient.SearchAsync<SearchDocument>(
                query,
                searchOptions,
                cancellationToken);

            var results = new List<ArticleSearchResult>();

            await foreach (var result in response.Value.GetResultsAsync())
            {
                results.Add(new ArticleSearchResult
                {
                    ArticleId = result.Document.GetString("article_id"),
                    Title = result.Document.GetString("title"),
                    Summary = result.Document.GetString("summary"),
                    Url = result.Document.ContainsKey("url")
                        ? result.Document.GetString("url")
                        : null,
                    Score = result.Score ?? 0.0
                });
            }

            _logger.LogInformation("Found {Count} article results", results.Count);

            return results;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Article search failed");
            return new List<ArticleSearchResult>();
        }
    }

    /// <summary>
    /// Find similar tickets using vector similarity.
    /// </summary>
    public async Task<List<SimilarTicketSearchResult>> FindSimilarTicketsAsync(
        string ticketText,
        int maxResults = 5,
        CancellationToken cancellationToken = default)
    {
        _logger.LogDebug("Finding similar tickets (TextLength: {Length})", ticketText.Length);

        try
        {
            var embedding = await _aiService.GetEmbeddingAsync(ticketText, cancellationToken);

            var searchOptions = new SearchOptions
            {
                Size = maxResults,
                Select = { "ticket_id", "category" }
            };

            var vectorQuery = new VectorizedQuery(embedding.ToArray())
            {
                KNearestNeighborsCount = maxResults,
                Fields = { "ticket_vector" }
            };

            searchOptions.VectorSearch = new()
            {
                Queries = { vectorQuery }
            };

            var response = await _searchClient.SearchAsync<SearchDocument>(
                "*", // Match all, rank by vector similarity
                searchOptions,
                cancellationToken);

            var results = new List<SimilarTicketSearchResult>();

            await foreach (var result in response.Value.GetResultsAsync())
            {
                results.Add(new SimilarTicketSearchResult
                {
                    TicketId = result.Document.GetString("ticket_id"),
                    SimilarityScore = result.Score ?? 0.0,
                    Category = result.Document.ContainsKey("category")
                        ? result.Document.GetString("category")
                        : null
                });
            }

            _logger.LogInformation("Found {Count} similar tickets", results.Count);

            return results;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Similar ticket search failed");
            return new List<SimilarTicketSearchResult>();
        }
    }
}

/// <summary>
/// Internal macro search result.
/// </summary>
public sealed record MacroSearchResult
{
    public string MacroId { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string Content { get; init; } = string.Empty;
    public double Score { get; init; }
    public string? Category { get; init; }
    public List<string>? Tags { get; init; }
}

/// <summary>
/// Internal article search result.
/// </summary>
public sealed record ArticleSearchResult
{
    public string ArticleId { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string Summary { get; init; } = string.Empty;
    public string? Url { get; init; }
    public double Score { get; init; }
}

/// <summary>
/// Internal similar ticket result.
/// </summary>
public sealed record SimilarTicketSearchResult
{
    public string TicketId { get; init; } = string.Empty;
    public double SimilarityScore { get; init; }
    public string? Category { get; init; }
}