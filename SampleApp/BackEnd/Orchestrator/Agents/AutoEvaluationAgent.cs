using Microsoft.Agents.AI;
using System.Text.Json;
using YourApp.Orchestrator.Memory;
using YourApp.Orchestrator.Models;
using YourApp.Orchestrator.Prompts;
using YourApp.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace YourApp.Orchestrator.Agents;

/// <summary>
/// Agent that evaluates the quality of outputs from other agents.
/// Acts as a quality assurance layer to ensure summary, sentiment, and macro suggestions are accurate.
/// </summary>
public sealed class AutoEvaluationAgent : BaseTicketAgent
{
    protected override string AgentName => "evaluation";
    protected override int CacheTTLMinutes => Config.GetValue("AgentSettings:EvaluationTTLMinutes", 7);

    public AutoEvaluationAgent(
        AiModelService aiService,
        PromptRegistry prompts,
        IMemoryStore redis,
        ICosmosStore cosmos,
        IConfiguration config,
        ILogger<AutoEvaluationAgent> logger)
        : base(aiService, prompts, redis, cosmos, config, logger)
    {
    }

    /// <summary>
    /// Execute evaluation of other agents' outputs.
    /// This agent DEPENDS on outputs from Summary, Sentiment, and Macro agents.
    /// </summary>
    public async Task<EvaluationResult> ExecuteAgentAsync(
        TicketDto ticket,
        SummaryResult summary,
        SentimentResult sentiment,
        MacroSuggestionResult macros,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default)
    {
        Logger.LogInformation("AutoEvaluationAgent: Evaluating outputs for ticket {TicketId}", ticket.Id);

        // Check cache
        if (!forceRefresh)
        {
            var cached = await GetCachedResultAsync<EvaluationResult>(ticket.Id);
            if (cached != null)
            {
                Logger.LogDebug("AutoEvaluationAgent: Cache HIT for ticket {TicketId}", ticket.Id);
                return cached;
            }
        }

        Logger.LogDebug("AutoEvaluationAgent: Cache MISS, evaluating outputs for ticket {TicketId}", ticket.Id);

        // Evaluate with retry
        var result = await ExecuteWithRetryAsync(
            async () => await EvaluateOutputsAsync(ticket, summary, sentiment, macros, cancellationToken),
            cancellationToken);

        // Persist
        await PersistResultAsync(ticket.Id, result);

        Logger.LogInformation(
            "AutoEvaluationAgent: Evaluated ticket {TicketId} - Overall: {OverallScore}/10, Approved: {Approved}",
            ticket.Id,
            result.OverallQualityScore,
            result.ApprovedForAutomation);

        return result;
    }

    private async Task<EvaluationResult> EvaluateOutputsAsync(
        TicketDto ticket,
        SummaryResult summary,
        SentimentResult sentiment,
        MacroSuggestionResult macros,
        CancellationToken cancellationToken)
    {
        // Build comprehensive evaluation prompt
        var prompt = BuildPrompt("evaluation_v1", new Dictionary<string, string>
        {
            ["TICKET_ID"] = ticket.Id,
            ["TICKET_SUBJECT"] = ticket.Subject ?? "No subject",
            ["TICKET_DESCRIPTION"] = ticket.Description ?? "No description",
            ["SUMMARY"] = summary.Summary,
            ["SUMMARY_DETAILED"] = summary.Detailed ?? "",
            ["SUMMARY_KEYPOINTS"] = string.Join(", ", summary.KeyPoints),
            ["SENTIMENT"] = sentiment.OverallSentiment,
            ["SENTIMENT_SCORE"] = sentiment.SentimentScore.ToString("F2"),
            ["EMOTIONAL_TONE"] = sentiment.EmotionalTone ?? "Unknown",
            ["URGENCY"] = sentiment.UrgencyLevel.ToString(),
            ["TOP_MACRO"] = macros.RecommendedMacroId ?? "None",
            ["MACRO_COUNT"] = macros.Suggestions.Count.ToString(),
            ["MACRO_REASONING"] = macros.Reasoning ?? ""
        });

        var systemPrompt = @"You are a quality assurance expert evaluating AI-generated ticket analysis outputs.
Assess the quality of the summary, sentiment analysis, and macro suggestions.

Output ONLY valid JSON:
{
  ""overallQualityScore"": 8,
  ""summaryQuality"": {
    ""score"": 9,
    ""feedback"": ""Clear and concise"",
    ""isComplete"": true,
    ""capturesMainIssue"": true
  },
  ""sentimentQuality"": {
    ""score"": 8,
    ""feedback"": ""Sentiment aligns with tone"",
    ""alignedWithContent"": true,
    ""urgencyAppropriate"": true
  },
  ""macroQuality"": {
    ""score"": 7,
    ""feedback"": ""Top macro is relevant"",
    ""topMacroRelevant"": true,
    ""relevantSuggestionsCount"": 3
  },
  ""warnings"": [""Summary could be more specific""],
  ""recommendations"": [""Consider adding technical details to summary""],
  ""approvedForAutomation"": true
}

Evaluation criteria:
- Summary: Is it accurate, concise, and captures the core issue?
- Sentiment: Does it match the ticket's emotional tone? Is urgency appropriate?
- Macros: Is the top suggestion relevant? Are there enough good options?
- Overall score: Average of individual scores (1-10)
- approvedForAutomation: true if overall >= 7 AND no critical issues";

        var response = await AiService.ChatAsync(systemPrompt, prompt, cancellationToken);

        // Parse evaluation
        try
        {
            var result = JsonSerializer.Deserialize<EvaluationResult>(
                response,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

            if (result == null)
                throw new InvalidOperationException("Failed to deserialize evaluation result");

            // Validate scores
            result = ValidateScores(result);

            return result;
        }
        catch (JsonException ex)
        {
            Logger.LogWarning(
                ex,
                "AutoEvaluationAgent: Failed to parse JSON for ticket {TicketId}. Raw response: {Response}",
                ticket.Id,
                response.Substring(0, Math.Min(200, response.Length)));

            // Fallback: neutral evaluation
            return new EvaluationResult
            {
                OverallQualityScore = 5,
                SummaryQuality = new SummaryEvaluation
                {
                    Score = 5,
                    Feedback = "Unable to evaluate",
                    IsComplete = true,
                    CapturesMainIssue = true
                },
                SentimentQuality = new SentimentEvaluation
                {
                    Score = 5,
                    Feedback = "Unable to evaluate",
                    AlignedWithContent = true,
                    UrgencyAppropriate = true
                },
                MacroQuality = new MacroEvaluation
                {
                    Score = 5,
                    Feedback = "Unable to evaluate",
                    TopMacroRelevant = false,
                    RelevantSuggestionsCount = 0
                },
                Warnings = new List<string> { "Evaluation parsing failed" },
                Recommendations = new List<string> { "Manual review recommended" },
                ApprovedForAutomation = false
            };
        }
    }

    private EvaluationResult ValidateScores(EvaluationResult result)
    {
        // Clamp all scores to 1-10
        var validatedSummary = result.SummaryQuality with
        {
            Score = Math.Clamp(result.SummaryQuality.Score, 1, 10)
        };

        var validatedSentiment = result.SentimentQuality with
        {
            Score = Math.Clamp(result.SentimentQuality.Score, 1, 10)
        };

        var validatedMacro = result.MacroQuality with
        {
            Score = Math.Clamp(result.MacroQuality.Score, 1, 10)
        };

        var validatedOverall = Math.Clamp(result.OverallQualityScore, 1, 10);

        // Recalculate overall score if it's inconsistent
        var calculatedOverall = (validatedSummary.Score + validatedSentiment.Score + validatedMacro.Score) / 3;
        
        if (Math.Abs(validatedOverall - calculatedOverall) > 2)
        {
            Logger.LogWarning(
                "AutoEvaluationAgent: Overall score {Reported} inconsistent with calculated {Calculated}, using calculated",
                validatedOverall,
                calculatedOverall);
            
            validatedOverall = (int)Math.Round(calculatedOverall);
        }

        return result with
        {
            OverallQualityScore = validatedOverall,
            SummaryQuality = validatedSummary,
            SentimentQuality = validatedSentiment,
            MacroQuality = validatedMacro,
            ApprovedForAutomation = validatedOverall >= 7 && !HasCriticalIssues(result)
        };
    }

    private bool HasCriticalIssues(EvaluationResult result)
    {
        // Check for critical warnings
        var criticalKeywords = new[] { "critical", "severe", "major issue", "incorrect" };
        
        return result.Warnings.Any(w => 
            criticalKeywords.Any(k => w.Contains(k, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>
    /// Framework-compatible method (optional).
    /// </summary>
    public async Task<AgentResult> RunAsFrameworkAgentAsync(
        AgentContext context,
        TicketDto ticket,
        SummaryResult summary,
        SentimentResult sentiment,
        MacroSuggestionResult macros,
        CancellationToken cancellationToken = default)
    {
        var result = await ExecuteAgentAsync(ticket, summary, sentiment, macros, false, cancellationToken);

        return new AgentResult
        {
            Status = AgentStatus.Success,
            Output = JsonSerializer.Serialize(result),
            Metadata = new Dictionary<string, object>
            {
                ["agent"] = AgentName,
                ["ticketId"] = ticket.Id,
                ["overallScore"] = result.OverallQualityScore,
                ["approved"] = result.ApprovedForAutomation
            }
        };
    }
}