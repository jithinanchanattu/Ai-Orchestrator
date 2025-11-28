using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace YourApp.Orchestrator.Tools;

/// <summary>
/// Configuration for controlling which tools are enabled and their behavior.
/// Provides a centralized way to disable/enable tools across all agents.
/// </summary>
public sealed class ToolConfig
{
    private readonly IConfiguration _config;
    private readonly ILogger<ToolConfig> _logger;

    public ToolConfig(IConfiguration config, ILogger<ToolConfig> logger)
    {
        _config = config;
        _logger = logger;
    }

    /// <summary>
    /// Is the Zendesk tool enabled?
    /// </summary>
    public bool AllowZendesk => _config.GetValue("Tools:AllowZendesk", true);

    /// <summary>
    /// Is the Search tool enabled?
    /// </summary>
    public bool AllowSearch => _config.GetValue("Tools:AllowSearch", true);

    /// <summary>
    /// Should PII be automatically filtered from tool outputs?
    /// </summary>
    public bool EnablePIIFiltering => _config.GetValue("Tools:EnablePIIFiltering", true);

    /// <summary>
    /// Maximum search results to return.
    /// </summary>
    public int MaxSearchResults => _config.GetValue("Tools:MaxSearchResults", 5);

    /// <summary>
    /// Verify if a tool is allowed to execute.
    /// </summary>
    public void EnsureToolAllowed(string toolName)
    {
        var allowed = toolName.ToLower() switch
        {
            "zendesk" => AllowZendesk,
            "search" => AllowSearch,
            _ => false
        };

        if (!allowed)
        {
            _logger.LogWarning("Tool {ToolName} is disabled via configuration", toolName);
            throw new ToolDisabledException($"Tool '{toolName}' is currently disabled");
        }
    }

    /// <summary>
    /// Log tool usage for audit/monitoring.
    /// </summary>
    public void LogToolUsage(string toolName, string operation, Dictionary<string, object>? parameters = null)
    {
        _logger.LogInformation(
            "Tool used: {ToolName}.{Operation} with parameters: {@Parameters}",
            toolName,
            operation,
            parameters ?? new Dictionary<string, object>());
    }
}

/// <summary>
/// Exception thrown when a tool is disabled via configuration.
/// </summary>
public sealed class ToolDisabledException : Exception
{
    public ToolDisabledException(string message) : base(message)
    {
    }
}