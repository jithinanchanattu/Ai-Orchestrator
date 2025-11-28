using YourApp.Orchestrator.Models;
using YourApp.Orchestrator.Memory;
using Microsoft.Extensions.Logging;
using System.Collections.Concurrent;

namespace YourApp.Orchestrator;

/// <summary>
/// Background processor for async ticket processing and batch operations.
/// Can be used with Azure Service Bus or background workers.
/// </summary>
public sealed class TicketProcessor
{
    private readonly IAgentOrchestrator _orchestrator;
    private readonly IMemoryStore _redis;
    private readonly ILogger<TicketProcessor> _logger;
    private readonly ConcurrentDictionary<string, ProcessingStatus> _processingStatus;

    public TicketProcessor(
        IAgentOrchestrator orchestrator,
        IMemoryStore redis,
        ILogger<TicketProcessor> logger)
    {
        _orchestrator = orchestrator;
        _redis = redis;
        _logger = logger;
        _processingStatus = new ConcurrentDictionary<string, ProcessingStatus>();
    }

    /// <summary>
    /// Process a ticket asynchronously (fire-and-forget pattern).
    /// </summary>
    public async Task<string> EnqueueTicketProcessingAsync(string ticketId)
    {
        var jobId = Guid.NewGuid().ToString();
        
        _processingStatus[jobId] = new ProcessingStatus
        {
            JobId = jobId,
            TicketId = ticketId,
            Status = "Queued",
            EnqueuedAt = DateTime.UtcNow
        };

        _logger.LogInformation("Enqueued ticket {TicketId} for processing (JobId: {JobId})", ticketId, jobId);

        // Fire-and-forget (consider using BackgroundService or Azure Service Bus in production)
        _ = Task.Run(async () => await ProcessTicketBackgroundAsync(jobId, ticketId));

        return jobId;
    }

    /// <summary>
    /// Get the status of an async processing job.
    /// </summary>
    public ProcessingStatus? GetJobStatus(string jobId)
    {
        return _processingStatus.TryGetValue(jobId, out var status) ? status : null;
    }

    /// <summary>
    /// Process multiple tickets in parallel with throttling.
    /// </summary>
    public async Task<BatchProcessingResult> ProcessBatchAsync(
        List<string> ticketIds,
        int maxParallelism = 5,
        CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("Starting batch processing for {Count} tickets (MaxParallelism: {MaxParallelism})", 
            ticketIds.Count, maxParallelism);

        var results = new ConcurrentBag<TicketAiResultDto>();
        var errors = new ConcurrentDictionary<string, string>();

        var semaphore = new SemaphoreSlim(maxParallelism, maxParallelism);

        var tasks = ticketIds.Select(async ticketId =>
        {
            await semaphore.WaitAsync(cancellationToken);
            try
            {
                var result = await _orchestrator.RunAllAgentsAsync(ticketId, false, null, cancellationToken);
                results.Add(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to process ticket {TicketId} in batch", ticketId);
                errors[ticketId] = ex.Message;
            }
            finally
            {
                semaphore.Release();
            }
        });

        await Task.WhenAll(tasks);

        _logger.LogInformation("Batch processing completed. Success: {SuccessCount}, Failures: {FailureCount}",
            results.Count, errors.Count);

        return new BatchProcessingResult
        {
            TotalCount = ticketIds.Count,
            SuccessCount = results.Count,
            FailureCount = errors.Count,
            Results = results.ToList(),
            Errors = errors
        };
    }

    /// <summary>
    /// Refresh stale cache entries for tickets that haven't been processed recently.
    /// </summary>
    public async Task RefreshStaleCacheAsync(
        List<string> ticketIds,
        TimeSpan cacheAge,
        CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("Refreshing stale cache for {Count} tickets (Age: {CacheAge})", 
            ticketIds.Count, cacheAge);

        foreach (var ticketId in ticketIds)
        {
            try
            {
                var cacheKey = $"summary:{ticketId}";
                var cached = await _redis.GetAsync<SummaryResult>(cacheKey);

                // Check if cache is stale (this is simplified - you'd track timestamps)
                if (cached == null)
                {
                    _logger.LogDebug("Cache miss for {TicketId}, triggering refresh", ticketId);
                    await _orchestrator.RunAllAgentsAsync(ticketId, true, null, cancellationToken);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to refresh cache for ticket {TicketId}", ticketId);
            }
        }
    }

    private async Task ProcessTicketBackgroundAsync(string jobId, string ticketId)
    {
        try
        {
            UpdateJobStatus(jobId, "Processing");

            var result = await _orchestrator.RunAllAgentsAsync(ticketId);

            UpdateJobStatus(jobId, "Completed", result);

            _logger.LogInformation("Background processing completed for ticket {TicketId} (JobId: {JobId})", 
                ticketId, jobId);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Background processing failed for ticket {TicketId} (JobId: {JobId})", 
                ticketId, jobId);
            
            UpdateJobStatus(jobId, "Failed", error: ex.Message);
        }
    }

    private void UpdateJobStatus(string jobId, string status, TicketAiResultDto? result = null, string? error = null)
    {
        if (_processingStatus.TryGetValue(jobId, out var currentStatus))
        {
            currentStatus.Status = status;
            currentStatus.CompletedAt = DateTime.UtcNow;
            currentStatus.Result = result;
            currentStatus.Error = error;
        }
    }
}

/// <summary>
/// Status tracking for async processing jobs.
/// </summary>
public sealed class ProcessingStatus
{
    public string JobId { get; init; } = string.Empty;
    public string TicketId { get; init; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public DateTime EnqueuedAt { get; init; }
    public DateTime? CompletedAt { get; set; }
    public TicketAiResultDto? Result { get; set; }
    public string? Error { get; set; }
}

/// <summary>
/// Result of batch processing operation.
/// </summary>
public sealed class BatchProcessingResult
{
    public int TotalCount { get; init; }
    public int SuccessCount { get; init; }
    public int FailureCount { get; init; }
    public List<TicketAiResultDto> Results { get; init; } = new();
    public ConcurrentDictionary<string, string> Errors { get; init; } = new();
}