using Microsoft.Extensions.Logging;
using System.Collections.Concurrent;

namespace YourApp.Orchestrator.Prompts;

/// <summary>
/// Central registry for AI prompt templates.
/// Loads templates from files and provides caching + versioning.
/// </summary>
public sealed class PromptRegistry
{
    private readonly ILogger<PromptRegistry> _logger;
    private readonly ConcurrentDictionary<string, string> _cache;
    private readonly string _templatesPath;

    public PromptRegistry(ILogger<PromptRegistry> logger)
    {
        _logger = logger;
        _cache = new ConcurrentDictionary<string, string>();
        
        // Templates path relative to application root
        _templatesPath = Path.Combine(AppContext.BaseDirectory, "Orchestrator", "Prompts", "Templates");

        EnsureTemplatesDirectoryExists();
    }

    /// <summary>
    /// Load a prompt template by name.
    /// Uses caching for performance.
    /// </summary>
    public string Load(string templateName)
    {
        // Check cache first
        if (_cache.TryGetValue(templateName, out var cachedTemplate))
        {
            _logger.LogDebug("Loaded prompt from cache: {TemplateName}", templateName);
            return cachedTemplate;
        }

        // Load from file
        var filePath = Path.Combine(_templatesPath, $"{templateName}.tpl");

        if (!File.Exists(filePath))
        {
            _logger.LogWarning("Prompt template not found: {TemplateName} at {FilePath}", templateName, filePath);
            return GetFallbackTemplate(templateName);
        }

        try
        {
            var template = File.ReadAllText(filePath);
            
            // Cache it
            _cache[templateName] = template;
            
            _logger.LogInformation("Loaded prompt template: {TemplateName} ({Length} chars)", templateName, template.Length);
            
            return template;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load prompt template: {TemplateName}", templateName);
            return GetFallbackTemplate(templateName);
        }
    }

    /// <summary>
    /// Reload a template from disk (bypass cache).
    /// Useful for hot-reloading during development.
    /// </summary>
    public string Reload(string templateName)
    {
        _cache.TryRemove(templateName, out _);
        return Load(templateName);
    }

    /// <summary>
    /// Clear all cached templates.
    /// </summary>
    public void ClearCache()
    {
        _cache.Clear();
        _logger.LogInformation("Cleared prompt template cache");
    }

    /// <summary>
    /// Get all available template names.
    /// </summary>
    public List<string> GetAvailableTemplates()
    {
        try
        {
            if (!Directory.Exists(_templatesPath))
                return new List<string>();

            return Directory.GetFiles(_templatesPath, "*.tpl")
                .Select(Path.GetFileNameWithoutExtension)
                .Where(name => !string.IsNullOrEmpty(name))
                .ToList()!;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to list available templates");
            return new List<string>();
        }
    }

    private void EnsureTemplatesDirectoryExists()
    {
        if (!Directory.Exists(_templatesPath))
        {
            _logger.LogWarning("Templates directory not found, creating: {Path}", _templatesPath);
            Directory.CreateDirectory(_templatesPath);
        }
    }

    private string GetFallbackTemplate(string templateName)
    {
        // Return minimal fallback templates
        return templateName switch
        {
            "summary_v1" => "Analyze this ticket and provide a concise summary:\n\n{TICKET_TEXT}",
            "sentiment_v1" => "Analyze the sentiment of this ticket:\n\n{TICKET_TEXT}",
            "macro_v1" => "Suggest relevant response templates for this ticket:\n\n{TICKET_DESCRIPTION}",
            "evaluation_v1" => "Evaluate the quality of these AI outputs:\n\nSummary: {SUMMARY}\nSentiment: {SENTIMENT}",
            _ => "Process this request: {INPUT}"
        };
    }
}