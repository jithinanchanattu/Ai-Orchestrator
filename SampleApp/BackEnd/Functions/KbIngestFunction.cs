using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;
using Azure.Search.Documents;
using Azure.Search.Documents.Models;
using YourApp.Services;
using System.Text.Json;

namespace YourApp.Functions;

/// <summary>
/// Azure Function that ingests knowledge base content (macros, articles) into Cognitive Search.
/// Runs on a timer schedule to keep the search index up-to-date.
/// Uses MSI for all Azure services (no credentials in code).
/// </summary>
public sealed class KbIngestFunction
{
    private readonly ZendeskService _zendeskService;
    private readonly AiModelService _aiService;
    private readonly SearchClient _searchClient;
    private readonly ILogger<KbIngestFunction> _logger;

    public KbIngestFunction(
        ZendeskService zendeskService,
        AiModelService aiService,
        SearchClient searchClient,
        ILogger<KbIngestFunction> logger)
    {
        _zendeskService = zendeskService;
        _aiService = aiService;
        _searchClient = searchClient;
        _logger = logger;
    }

    /// <summary>
    /// Timer trigger: Runs daily at 2 AM UTC.
    /// Cron format: {second} {minute} {hour} {day} {month} {day-of-week}
    /// </summary>
    [Function("KbIngestFunction")]
    public async Task RunAsync(
        [TimerTrigger("0 0 2 * * *")] TimerInfo timerInfo,
        FunctionContext context)
    {
        _logger.LogInformation("KB Ingestion started at {Time}", DateTime.UtcNow);

        try
        {
            // Step 1: Fetch macros from Zendesk
            var macros = await FetchMacrosFromZendeskAsync();
            _logger.LogInformation("Fetched {Count} macros from Zendesk", macros.Count);

            // Step 2: Generate embeddings for each macro
            var documents = await GenerateEmbeddingsAsync(macros);
            _logger.LogInformation("Generated embeddings for {Count} documents", documents.Count);

            // Step 3: Upload to Cognitive Search
            var uploadedCount = await UploadToSearchIndexAsync(documents);
            _logger.LogInformation("Uploaded {Count} documents to search index", uploadedCount);

            _logger.LogInformation(
                "KB Ingestion completed successfully. Total: {Total} macros, Uploaded: {Uploaded}",
                macros.Count,
                uploadedCount);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "KB Ingestion failed");
            throw;
        }
    }

    /// <summary>
    /// Fetch macros from Zendesk API.
    /// In production, this would fetch from Zendesk's macros endpoint.
    /// </summary>
    private async Task<List<MacroDocument>> FetchMacrosFromZendeskAsync()
    {
        // NOTE: This is a simplified example. In production, you'd call:
        // GET https://{subdomain}.zendesk.com/api/v2/macros.json
        
        _logger.LogDebug("Fetching macros from Zendesk");

        // For this example, we'll simulate fetching macros
        // In production, replace with actual Zendesk API calls
        var macros = new List<MacroDocument>
        {
            new MacroDocument
            {
                MacroId = "macro_password_reset",
                Title = "Password Reset Instructions",
                Content = @"Hello! I understand you're having trouble resetting your password. Here's how to do it:

1. Go to the login page and click 'Forgot Password'
2. Enter your email address
3. Check your email for the reset link (check spam folder if needed)
4. Click the link and create a new password
5. Make sure your password is at least 8 characters with 1 uppercase, 1 number

If the reset link has expired (they're only valid for 24 hours), just request a new one.

Need more help? Reply to this email and we'll assist you further!",
                Category = "Account",
                Tags = new List<string> { "password", "reset", "login", "authentication", "account-access" }
            },
            new MacroDocument
            {
                MacroId = "macro_billing_question",
                Title = "Billing Question Response",
                Content = @"Thanks for reaching out about your billing!

To help you quickly, here's where you can find billing information:
1. Log into your account
2. Navigate to Settings > Billing
3. You'll see your current plan, payment method, and invoice history

Common billing questions:
- To update payment method: Settings > Billing > Payment Method
- To download invoices: Settings > Billing > Invoice History
- To change plans: Settings > Billing > Change Plan

If you need specific billing assistance, please let me know:
- What specific billing information do you need?
- Is there a charge you have questions about?

I'm here to help!",
                Category = "Billing",
                Tags = new List<string> { "billing", "invoice", "payment", "subscription", "charges" }
            },
            new MacroDocument
            {
                MacroId = "macro_feature_request",
                Title = "Feature Request Acknowledgment",
                Content = @"Thank you for taking the time to share your feature suggestion!

I've logged your request: [FEATURE DESCRIPTION]

Here's what happens next:
1. Your request is added to our feature request database
2. Our product team reviews all requests during planning cycles
3. Requests with high demand are prioritized for development
4. You'll receive updates if your feature is planned for release

While I can't guarantee implementation timelines, your feedback directly influences our product roadmap. We truly appreciate customers like you who help us improve!

Want to increase visibility for this feature?
- Share it in our community forum
- Encourage others who want this feature to contact us

Is there anything else I can help you with today?",
                Category = "Feature Request",
                Tags = new List<string> { "feature", "request", "enhancement", "suggestion", "product" }
            }
        };

        // Simulate API delay
        await Task.Delay(100);

        return macros;
    }

    /// <summary>
    /// Generate embeddings for macro content.
    /// </summary>
    private async Task<List<SearchDocument>> GenerateEmbeddingsAsync(List<MacroDocument> macros)
    {
        var documents = new List<SearchDocument>();

        foreach (var macro in macros)
        {
            try
            {
                // Generate embedding for the macro content
                var embedding = await _aiService.GetEmbeddingAsync(macro.Content);

                var searchDoc = new SearchDocument
                {
                    ["macro_id"] = macro.MacroId,
                    ["title"] = macro.Title,
                    ["content"] = macro.Content,
                    ["category"] = macro.Category,
                    ["tags"] = macro.Tags.ToArray(),
                    ["content_vector"] = embedding,
                    ["last_updated"] = DateTime.UtcNow
                };

                documents.Add(searchDoc);

                _logger.LogDebug(
                    "Generated embedding for macro: {MacroId} (Dimensions: {Dimensions})",
                    macro.MacroId,
                    embedding.Length);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to generate embedding for macro: {MacroId}", macro.MacroId);
            }
        }

        return documents;
    }

    /// <summary>
    /// Upload documents to Cognitive Search index.
    /// </summary>
    private async Task<int> UploadToSearchIndexAsync(List<SearchDocument> documents)
    {
        if (!documents.Any())
        {
            _logger.LogWarning("No documents to upload");
            return 0;
        }

        try
        {
            // Upload in batches of 100 (Cognitive Search limit)
            const int batchSize = 100;
            int uploadedCount = 0;

            for (int i = 0; i < documents.Count; i += batchSize)
            {
                var batch = documents.Skip(i).Take(batchSize).ToList();

                var uploadResult = await _searchClient.UploadDocumentsAsync(batch);

                var succeeded = uploadResult.Value.Results.Count(r => r.Succeeded);
                var failed = uploadResult.Value.Results.Count(r => !r.Succeeded);

                uploadedCount += succeeded;

                _logger.LogInformation(
                    "Batch upload: {Succeeded} succeeded, {Failed} failed",
                    succeeded,
                    failed);

                // Log failures
                foreach (var result in uploadResult.Value.Results.Where(r => !r.Succeeded))
                {
                    _logger.LogError(
                        "Failed to upload document {Key}: {Error}",
                        result.Key,
                        result.ErrorMessage);
                }
            }

            return uploadedCount;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to upload documents to search index");
            throw;
        }
    }

    /// <summary>
    /// Manual trigger endpoint for on-demand ingestion.
    /// </summary>
    [Function("KbIngestManual")]
    public async Task<string> RunManualAsync(
        [HttpTrigger(Microsoft.Azure.Functions.Worker.AuthorizationLevel.Function, "post")] 
        Microsoft.Azure.Functions.Worker.Http.HttpRequestData req,
        FunctionContext context)
    {
        _logger.LogInformation("Manual KB Ingestion triggered");

        try
        {
            // Run the ingestion
            await RunAsync(new TimerInfo(), context);

            return "KB Ingestion completed successfully";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Manual KB Ingestion failed");
            return $"KB Ingestion failed: {ex.Message}";
        }
    }
}

/// <summary>
/// Represents a macro document from Zendesk.
/// </summary>
internal sealed record MacroDocument
{
    public string MacroId { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string Content { get; init; } = string.Empty;
    public string Category { get; init; } = string.Empty;
    public List<string> Tags { get; init; } = new();
}

/// <summary>
/// Timer information for scheduled functions.
/// </summary>
public sealed class TimerInfo
{
    public bool IsPastDue { get; init; }
}