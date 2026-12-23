namespace StockPilot.Domain.Audit;

public sealed class AuditEntry
{
    private AuditEntry() { }

    public AuditEntry(string entityType, int entityId, string entityLabel, string actorId,
        string actorEmail, string action, string oldValue, string newValue)
    {
        EntityType = entityType;
        EntityId = entityId;
        EntityLabel = entityLabel;
        ActorId = actorId;
        ActorEmail = actorEmail;
        Action = action;
        OldValue = oldValue;
        NewValue = newValue;
        OccurredUtc = DateTime.UtcNow;
    }

    public long Id { get; private set; }
    public string EntityType { get; private set; } = string.Empty;
    public int EntityId { get; private set; }
    public string EntityLabel { get; private set; } = string.Empty;
    public string ActorId { get; private set; } = string.Empty;
    public string ActorEmail { get; private set; } = string.Empty;
    public string Action { get; private set; } = string.Empty;
    public string OldValue { get; private set; } = string.Empty;
    public string NewValue { get; private set; } = string.Empty;
    public DateTime OccurredUtc { get; private set; }
}
