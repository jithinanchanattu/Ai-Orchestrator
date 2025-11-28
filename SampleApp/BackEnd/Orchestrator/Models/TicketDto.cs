namespace YourApp.Orchestrator.Models;

/// <summary>
/// Represents a support ticket from Zendesk.
/// This is the primary input to all agents.
/// </summary>
public sealed record TicketDto
{
    /// <summary>
    /// Zendesk ticket ID.
    /// </summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>
    /// Ticket subject/title.
    /// </summary>
    public string? Subject { get; init; }

    /// <summary>
    /// Ticket description (initial customer message).
    /// </summary>
    public string? Description { get; init; }

    /// <summary>
    /// Follow-up comments/replies in chronological order.
    /// </summary>
    public List<string>? Comments { get; init; }

    /// <summary>
    /// Ticket priority (Low, Normal, High, Urgent).
    /// </summary>
    public string? Priority { get; init; }

    /// <summary>
    /// Ticket status (Open, Pending, Solved, Closed).
    /// </summary>
    public string? Status { get; init; }

    /// <summary>
    /// Ticket tags for categorization.
    /// </summary>
    public List<string>? Tags { get; init; }

    /// <summary>
    /// Customer/requester name.
    /// </summary>
    public string? RequesterName { get; init; }

    /// <summary>
    /// Customer email.
    /// </summary>
    public string? RequesterEmail { get; init; }

    /// <summary>
    /// Assigned agent (if any).
    /// </summary>
    public string? AssignedAgent { get; init; }

    /// <summary>
    /// Ticket creation timestamp.
    /// </summary>
    public DateTime? CreatedAt { get; init; }

    /// <summary>
    /// Last update timestamp.
    /// </summary>
    public DateTime? UpdatedAt { get; init; }

    /// <summary>
    /// Full text of ticket (subject + description + all comments concatenated).
    /// Used for AI processing.
    /// </summary>
    public string FullText => BuildFullText();

    private string BuildFullText()
    {
        var parts = new List<string>();

        if (!string.IsNullOrWhiteSpace(Subject))
            parts.Add($"Subject: {Subject}");

        if (!string.IsNullOrWhiteSpace(Description))
            parts.Add($"Description: {Description}");

        if (Comments != null && Comments.Any())
        {
            parts.Add("Comments:");
            parts.AddRange(Comments.Select((c, i) => $"[{i + 1}] {c}"));
        }

        return string.Join("\n\n", parts);
    }
}