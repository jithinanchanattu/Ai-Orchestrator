using MediatR;
using YourApp.Orchestrator.Models;

namespace YourApp.MediatR.Commands;

/// <summary>
/// Command to process a ticket through all AI agents.
/// </summary>
public sealed record ProcessTicketCommand : IRequest<TicketAiResultDto>
{
    public string TicketId { get; init; } = string.Empty;
    
    /// <summary>
    /// Force reprocessing even if cached results exist.
    /// </summary>
    public bool ForceRefresh { get; init; }
    
    /// <summary>
    /// Specific agents to run (null = all agents).
    /// </summary>
    public List<string>? AgentsToRun { get; init; }
    
    /// <summary>
    /// User context for audit trail.
    /// </summary>
    public string? RequestedBy { get; init; }
}