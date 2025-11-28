/// <summary>
/// Result from the Summarization Agent.
/// </summary>
public sealed record SummaryResult
{
    public string Summary { get; init; } = string.Empty;
    
    public string? Detailed { get; init; }
    
    public List<string> KeyPoints { get; init; } = new();
    
    public string? Category { get; init; }
    
    public int ConfidenceScore { get; init; }
}