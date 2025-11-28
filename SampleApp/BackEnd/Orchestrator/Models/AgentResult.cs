namespace Microsoft.Agents.AI;

/// <summary>
/// Result from an agent execution in the Microsoft Agent Framework.
/// This is used when running agents via the framework runtime (optional).
/// </summary>
public sealed class AgentResult
{
    public AgentStatus Status { get; init; }
    public string Output { get; init; } = string.Empty;
    public Dictionary<string, object> Metadata { get; init; } = new();
    public string? ErrorMessage { get; init; }
}

/// <summary>
/// Agent execution status.
/// </summary>
public enum AgentStatus
{
    Success,
    Failed,
    PartialSuccess,
    Cancelled
}

/// <summary>
/// Agent execution context (simplified for this implementation).
/// The actual framework provides a richer context object.
/// </summary>
public sealed class AgentContext
{
    public string SessionId { get; init; } = Guid.NewGuid().ToString();
    public Dictionary<string, object> Variables { get; init; } = new();
    public CancellationToken CancellationToken { get; init; }
}

/// <summary>
/// Placeholder for IChatClient interface from Microsoft.Agents.AI.
/// The actual framework provides a more complete interface.
/// </summary>
public interface IChatClient
{
    Task<ChatCompletion> GetChatCompletionAsync(
        ChatCompletionRequest request,
        CancellationToken cancellationToken = default);

    IAsyncEnumerable<ChatCompletionChunk> StreamChatCompletionAsync(
        ChatCompletionRequest request,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Chat completion request structure.
/// </summary>
public sealed class ChatCompletionRequest
{
    public List<ChatMessage> Messages { get; init; } = new();
    public int? MaxTokens { get; init; }
    public double? Temperature { get; init; }
    public double? TopP { get; init; }
    public double? FrequencyPenalty { get; init; }
    public double? PresencePenalty { get; init; }
    public List<object>? Tools { get; init; }
    public object? ToolChoice { get; init; }
}

/// <summary>
/// Chat completion response structure.
/// </summary>
public sealed class ChatCompletion
{
    public string Id { get; init; } = string.Empty;
    public string Model { get; init; } = string.Empty;
    public DateTimeOffset Created { get; init; }
    public List<ChatChoice> Choices { get; init; } = new();
    public CompletionUsage Usage { get; init; } = new();
}

public sealed class ChatChoice
{
    public int Index { get; init; }
    public ChatMessage Message { get; init; } = new();
    public string? FinishReason { get; init; }
}

public sealed class ChatMessage
{
    public string Role { get; init; } = string.Empty;
    public string? Content { get; init; }
    public List<ToolCall>? ToolCalls { get; init; }
}

public sealed class ToolCall
{
    public string Id { get; init; } = string.Empty;
    public string Type { get; init; } = string.Empty;
    public FunctionCall Function { get; init; } = new();
}

public sealed class FunctionCall
{
    public string Name { get; init; } = string.Empty;
    public string Arguments { get; init; } = string.Empty;
}

public sealed class CompletionUsage
{
    public int PromptTokens { get; init; }
    public int CompletionTokens { get; init; }
    public int TotalTokens { get; init; }
}

public sealed class ChatCompletionChunk
{
    public string Id { get; init; } = string.Empty;
    public string Model { get; init; } = string.Empty;
    public DateTimeOffset Created { get; init; }
    public List<ChatChoiceChunk> Choices { get; init; } = new();
}

public sealed class ChatChoiceChunk
{
    public int Index { get; init; }
    public ChatMessageDelta Delta { get; init; } = new();
    public string? FinishReason { get; init; }
}

public sealed class ChatMessageDelta
{
    public string? Role { get; init; }
    public string? Content { get; init; }
}