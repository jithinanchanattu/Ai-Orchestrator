/// <summary>
/// Result from the Macro Suggestion Agent.
/// </summary>
public sealed record MacroSuggestionResult
{
    public List<MacroSuggestion> Suggestions { get; init; } = new();
    
    public string? RecommendedMacroId { get; init; }
    
    public string? Reasoning { get; init; }
}

public sealed record MacroSuggestion
{
    public string MacroId { get; init; } = string.Empty;
    
    public string MacroTitle { get; init; } = string.Empty;
    
    public double RelevanceScore { get; init; } // 0.0 to 1.0
    
    public string? MacroContent { get; init; }
    
    public List<string> MatchedKeywords { get; init; } = new();
}