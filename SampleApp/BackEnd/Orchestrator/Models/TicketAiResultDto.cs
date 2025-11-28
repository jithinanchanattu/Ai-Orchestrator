
namespace YourApp.Orchestrator.Models;

/// <summary>
/// Combined result from all AI agents for a ticket.
/// </summary>
public sealed record TicketAiResultDto
{
    public string TicketId { get; init; } = string.Empty;
    
    public SummaryResult? Summary { get; init; }
    
    public SentimentResult? Sentiment { get; init; }
    
    public MacroSuggestionResult? MacroSuggestions { get; init; }
    
    public EvaluationResult? Evaluation { get; init; }
    
    public string? CacheSource { get; init; }
    
    public DateTime ProcessedAt { get; init; }
}