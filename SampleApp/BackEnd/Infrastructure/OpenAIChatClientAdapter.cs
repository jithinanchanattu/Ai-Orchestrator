using Azure.AI.OpenAI;
using Microsoft.Agents.AI;
using System.Threading;
using System.Threading.Tasks;

namespace YourApp.Infrastructure;

/// <summary>
/// Adapter to use Azure OpenAI with the Microsoft Agent Framework IChatClient interface.
/// This allows agents to use Azure OpenAI via MSI.
/// </summary>
public class OpenAIChatClientAdapter : IChatClient
{
    private readonly OpenAIClient _openAiClient;
    private readonly string _deploymentName;

    public OpenAIChatClientAdapter(OpenAIClient openAiClient, string deploymentName)
    {
        _openAiClient = openAiClient;
        _deploymentName = deploymentName;
    }

    public async Task<ChatCompletion> GetChatCompletionAsync(
        ChatCompletionRequest request, 
        CancellationToken cancellationToken = default)
    {
        var options = new ChatCompletionsOptions(_deploymentName, request.Messages);
        
        // Map request properties
        options.MaxTokens = request.MaxTokens;
        options.Temperature = request.Temperature;
        options.TopP = request.TopP;
        options.FrequencyPenalty = request.FrequencyPenalty;
        options.PresencePenalty = request.PresencePenalty;

        if (request.Tools != null)
        {
            foreach (var tool in request.Tools)
            {
                options.Tools.Add(tool);
            }
        }

        if (request.ToolChoice != null)
        {
            options.ToolChoice = request.ToolChoice;
        }

        var response = await _openAiClient.GetChatCompletionsAsync(options, cancellationToken);

        // Map response to Agent Framework ChatCompletion
        return new ChatCompletion
        {
            Id = response.Value.Id,
            Model = response.Value.Model,
            Created = response.Value.Created,
            Choices = response.Value.Choices.Select(c => new ChatChoice
            {
                Index = c.Index,
                Message = new ChatMessage
                {
                    Role = c.Message.Role.ToString(),
                    Content = c.Message.Content,
                    ToolCalls = c.Message.ToolCalls?.Select(tc => new ToolCall
                    {
                        Id = tc.Id,
                        Type = tc.Type.ToString(),
                        Function = new FunctionCall
                        {
                            Name = tc.Function.Name,
                            Arguments = tc.Function.Arguments
                        }
                    }).ToList()
                },
                FinishReason = c.FinishReason?.ToString()
            }).ToList(),
            Usage = new CompletionUsage
            {
                PromptTokens = response.Value.Usage.PromptTokens,
                CompletionTokens = response.Value.Usage.CompletionTokens,
                TotalTokens = response.Value.Usage.TotalTokens
            }
        };
    }

    public async IAsyncEnumerable<ChatCompletionChunk> StreamChatCompletionAsync(
        ChatCompletionRequest request, 
        CancellationToken cancellationToken = default)
    {
        var options = new ChatCompletionsOptions(_deploymentName, request.Messages)
        {
            MaxTokens = request.MaxTokens,
            Temperature = request.Temperature
        };

        await foreach (var update in _openAiClient.GetChatCompletionsStreamingAsync(options, cancellationToken))
        {
            yield return new ChatCompletionChunk
            {
                Id = update.Id,
                Model = update.Model,
                Created = update.Created,
                Choices = update.Choices.Select(c => new ChatChoiceChunk
                {
                    Index = c.Index,
                    Delta = new ChatMessageDelta
                    {
                        Role = c.Delta?.Role?.ToString(),
                        Content = c.Delta?.Content
                    },
                    FinishReason = c.FinishReason?.ToString()
                }).ToList()
            };
        }
    }
}