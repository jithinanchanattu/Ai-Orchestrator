/// <summary>
/// Result from the Auto-Evaluation Agent.
/// </summary>
public sealed record EvaluationResult
{
    public int OverallQualityScore { get; init; } // 1-10
    
    public SummaryEvaluation SummaryQuality { get; init; } = new();
    
    public SentimentEvaluation SentimentQuality { get; init; } = new();
    
    public MacroEvaluation MacroQuality { get; init; } = new();
    
    public List<string> Warnings { get; init; } = new();
    
    public List<string> Recommendations { get; init; } = new();
    
    public bool ApprovedForAutomation { get; init; }
}

public sealed record SummaryEvaluation
{
    public int Score { get; init; } // 1-10
    public string? Feedback { get; init; }
    public bool IsComplete { get; init; }
    public bool CapturesMainIssue { get; init; }
}

public sealed record SentimentEvaluation
{
    public int Score { get; init; } // 1-10
    public string? Feedback { get; init; }
    public bool AlignedWithContent { get; init; }
    public bool UrgencyAppropriate { get; init; }
}

public sealed record MacroEvaluation
{
    public int Score { get; init; } // 1-10
    public string? Feedback { get; init; }
    public bool TopMacroRelevant { get; init; }
    public int RelevantSuggestionsCount { get; init; }
}