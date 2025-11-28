using YourApp.Services;
using Microsoft.Extensions.Logging;

namespace YourApp.Orchestrator.Tools;

/// <summary>
/// Controlled exposure wrapper for Cognitive Search operations.
/// Provides safe, filtered access to knowledge base search for agents.
/// </summary>
public sealed class SearchTool
{
    private readonly CognitiveSearchService _searchService;
    private readonly ToolConfig _toolConfig;
    private readonly ILogger<SearchTool> _logger;

    public SearchTool(
        CognitiveSearchService searchService,
        ToolConfig toolConfig,
        ILogger<SearchTool> logger)
    {
        _searchService = searchService;
        _toolConfig = toolConfig;
        _logger = logger;
    }

    /// <summary>
    /// Search for relevant macros/templates based on query.
    /// Returns controlled, safe results with relevance scoring.
    /// </summary>
    public async Task<List<SearchResult>> SearchMacrosAsync(
        string query,
        int maxResults = 5,
        CancellationToken cancellationToken = default)
    {
        // Check if tool is enabled
        _toolConfig.EnsureToolAllowed("search");

        // Enforce max results limit from config
        var limitedMaxResults = Math.Min(maxResults, _toolConfig.MaxSearchResults);

        _toolConfig.LogToolUsage("search", "SearchMacros", new Dictionary<string, object>
        {
            ["query"] = query,
            ["maxResults"] = limitedMaxResults
        });

        // Validate query
        if (string.IsNullOrWhiteSpace(query))
        {
            _logger.LogWarning("Empty search query provided");
            return new List<SearchResult>();
        }

        if (query.Length > 500)
        {
            _logger.LogWarning("Search query too long ({Length} chars), truncating", query.Length);
            query = query.Substring(0, 500);
        }

        // Execute search via internal service
        var rawResults = await _searchService.SearchMacrosAsync(
            query, 
            limitedMaxResults, 
            cancellationToken);

        // Convert to safe DTO and apply filtering
        var safeResults = rawResults
            .Select(r => new SearchResult
            {
                MacroId = r.MacroId,
                Title = SanitizeText(r.Title),
                Content = SanitizeText(r.Content, truncate: true),
                Score = r.Score,
                Category = r.Category,
                Tags = r.Tags
            })
            .ToList();

        _logger.LogInformation(
            "Search returned {Count} macro results for query: {Query}",
            safeResults.Count,
            query.Length > 50 ? query.Substring(0, 50) + "..." : query);

        return safeResults;
    }

    /// <summary>
    /// Search knowledge base articles.
    /// Returns article summaries, not full content.
    /// </summary>
    public async Task<List<ArticleResult>> SearchArticlesAsync(
        string query,
        int maxResults = 5,
        CancellationToken cancellationToken = default)
    {
        _toolConfig.EnsureToolAllowed("search");

        var limitedMaxResults = Math.Min(maxResults, _toolConfig.MaxSearchResults);

        _toolConfig.LogToolUsage("search", "SearchArticles", new Dictionary<string, object>
        {
            ["query"] = query,
            ["maxResults"] = limitedMaxResults
        });

        var rawResults = await _searchService.SearchArticlesAsync(
            query,
            limitedMaxResults,
            cancellationToken);

        var safeResults = rawResults
            .Select(r => new ArticleResult
            {
                ArticleId = r.ArticleId,
                Title = SanitizeText(r.Title),
                Summary = SanitizeText(r.Summary, truncate: true),
                Url = r.Url,
                Score = r.Score
            })
            .ToList();

        _logger.LogInformation(
            "Search returned {Count} article results for query: {Query}",
            safeResults.Count,
            query.Length > 50 ? query.Substring(0, 50) + "..." : query);

        return safeResults;
    }

    /// <summary>
    /// Get similar tickets based on semantic similarity.
    /// Returns only ticket IDs and similarity scores.
    /// </summary>
    public async Task<List<SimilarTicketResult>> FindSimilarTicketsAsync(
        string ticketText,
        int maxResults = 5,
        CancellationToken cancellationToken = default)
    {
        _toolConfig.EnsureToolAllowed("search");

        var limitedMaxResults = Math.Min(maxResults, _toolConfig.MaxSearchResults);

        _toolConfig.LogToolUsage("search", "FindSimilarTickets", new Dictionary<string, object>
        {
            ["textLength"] = ticketText.Length,
            ["maxResults"] = limitedMaxResults
        });

        var results = await _searchService.FindSimilarTicketsAsync(
            ticketText,
            limitedMaxResults,
            cancellationToken);

        _logger.LogInformation("Found {Count} similar tickets", results.Count);

        return results
            .Select(r => new SimilarTicketResult
            {
                TicketId = r.TicketId,
                SimilarityScore = r.SimilarityScore,
                Category = r.Category
            })
            .ToList();
    }

    /// <summary>
    /// Sanitize text for safe output.
    /// </summary>
    private string SanitizeText(string? text, bool truncate = false)
    {
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;

        // Apply PII filtering if enabled
        var sanitized = _toolConfig.EnablePIIFiltering
            ? PIIFilter.FilterPII(text)
            : text;

        // Truncate if requested (for content fields)
        if (truncate && sanitized.Length > 500)
        {
            sanitized = sanitized.Substring(0, 500) + "...";
        }

        return sanitized;
    }
}

/// <summary>
/// Safe search result for macros/templates.
/// </summary>
public sealed record SearchResult
{
    public string MacroId { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string Content { get; init; } = string.Empty;
    public double Score { get; init; }
    public string? Category { get; init; }
    public List<string>? Tags { get; init; }
}

/// <summary>
/// Safe article search result.
/// </summary>
public sealed record ArticleResult
{
    public string ArticleId { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string Summary { get; init; } = string.Empty;
    public string? Url { get; init; }
    public double Score { get; init; }
}

/// <summary>
/// Similar ticket result (minimal exposure).
/// </summary>
public sealed record SimilarTicketResult
{
    public string TicketId { get; init; } = string.Empty;
    public double SimilarityScore { get; init; }
    public string? Category { get; init; }
}