/// <summary>
/// Result from the Sentiment Agent.
/// </summary>
public sealed record SentimentResult
{
    public string OverallSentiment { get; init; } = string.Empty; // Positive, Negative, Neutral, Mixed
    
    public double SentimentScore { get; init; } // -1.0 to 1.0
    
    public string? EmotionalTone { get; init; } // Angry, Frustrated, Happy, Confused, etc.
    
    public int UrgencyLevel { get; init; } // 1-5 scale
    
    public bool RequiresImmediateAttention { get; init; }
    
    public string? Reasoning { get; init; }
}