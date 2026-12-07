using Microsoft.Extensions.AI;

namespace MongoDB.AgentFramework;

/// <summary>A scored semantic Memory search result.</summary>
public sealed record MongoDBMemorySearchResult(
    string MemoryId,
    ChatMessage Message,
    double Score,
    string? SessionId);

/// <summary>Content-free administrative metadata for one memory.</summary>
public sealed record MongoDBMemoryMetadata(
    string MemoryId,
    string Role,
    DateTimeOffset CreatedAt,
    string? ApplicationId,
    string? AgentId,
    string? UserId,
    string? SessionId,
    DateTimeOffset? ExpiresAt);

/// <summary>A bounded keyset-paginated metadata page.</summary>
public sealed record MongoDBMemoryMetadataPage(
    IReadOnlyList<MongoDBMemoryMetadata> Items,
    string? NextCursor);

/// <summary>One memory entry, including content, inside an explicit authorization scope.</summary>
public sealed record MongoDBMemoryEntry(
    string MemoryId,
    string Role,
    string Content,
    DateTimeOffset CreatedAt,
    string? ApplicationId,
    string? AgentId,
    string? UserId,
    string? SessionId,
    string? MessageId,
    DateTimeOffset? ExpiresAt);

/// <summary>A bounded keyset-paginated page of memory entries.</summary>
public sealed record MongoDBMemoryEntryPage(
    IReadOnlyList<MongoDBMemoryEntry> Items,
    string? NextCursor);

/// <summary>
/// Origin criteria for finding or deleting memories. Criteria are combined with AND and cannot
/// widen the caller-supplied authorization scope. Time bounds are inclusive UTC instants.
/// </summary>
public sealed class MongoDBMemoryOriginFilter
{
    /// <summary>Gets or sets the session id to match.</summary>
    public string? SessionId { get; init; }

    /// <summary>Gets or sets the user id to match.</summary>
    public string? UserId { get; init; }

    /// <summary>Gets or sets the source message id to match.</summary>
    public string? MessageId { get; init; }

    /// <summary>Gets or sets the inclusive lower bound on <c>created_at</c>.</summary>
    public DateTimeOffset? CreatedFrom { get; init; }

    /// <summary>Gets or sets the inclusive upper bound on <c>created_at</c>.</summary>
    public DateTimeOffset? CreatedTo { get; init; }

    /// <summary>Gets whether at least one origin criterion is set.</summary>
    public bool HasCriteria =>
        SessionId is not null ||
        UserId is not null ||
        MessageId is not null ||
        CreatedFrom is not null ||
        CreatedTo is not null;

    /// <summary>Validates origin criteria without contacting MongoDB.</summary>
    public void Validate(bool requireCriteria)
    {
        if (requireCriteria && !HasCriteria)
        {
            throw new MongoDBConfigurationException(
                "At least one origin criterion is required. Delete the whole session or user with " +
                "ClearSessionAsync or ClearUserAsync instead.");
        }

        RequireOptional(SessionId, nameof(SessionId));
        RequireOptional(UserId, nameof(UserId));
        RequireOptional(MessageId, nameof(MessageId));
        if (CreatedFrom is { } from && CreatedTo is { } to && from > to)
        {
            throw new MongoDBConfigurationException("CreatedFrom must not be later than CreatedTo.");
        }
    }

    private static void RequireOptional(string? value, string name)
    {
        if (value is not null && string.IsNullOrWhiteSpace(value))
        {
            throw new MongoDBConfigurationException($"{name} must not be empty.");
        }
    }
}
