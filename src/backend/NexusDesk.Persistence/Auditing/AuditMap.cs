namespace NexusDesk.Persistence.Auditing;

/// <summary>Implemented by module DbContexts whose changes go into the audit log.</summary>
public interface IAuditedContext
{
    /// <summary>Which entity types are audited and which record they belong to.</summary>
    AuditMap AuditMap { get; }
}

/// <summary>
/// The audited entity types of one module. An aggregate root is logged as the record itself; its children
/// (contacts, invoice lines, …) are logged as parts of their root, so a record's history shows all of it.
/// Entity types not listed here are not audited (e.g. number counters, Identity's user table with password hashes).
/// </summary>
public sealed class AuditMap
{
    private readonly Dictionary<Type, Target> _targets = [];

    public AuditMap Root<T>(string entityType, Func<T, Guid> id, Func<T, string?> label)
        where T : class
    {
        _targets[typeof(T)] = new Target(entityType, null, e => id((T)e), e => null, e => label((T)e));
        return this;
    }

    public AuditMap Part<T>(string entityType, string part, Func<T, Guid> rootId, Func<T, Guid?> partId)
        where T : class
    {
        _targets[typeof(T)] = new Target(entityType, part, e => rootId((T)e), e => partId((T)e), null);
        return this;
    }

    internal Target? Find(Type type) => _targets.GetValueOrDefault(type);

    internal sealed record Target(
        string EntityType,
        string? Part,
        Func<object, Guid> EntityId,
        Func<object, Guid?> PartId,
        Func<object, string?>? Label);
}
