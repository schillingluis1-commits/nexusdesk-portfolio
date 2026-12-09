namespace NexusDesk.Persistence.Auditing;

/// <summary>
/// One change to one record, as stored in <c>audit.entries</c>. Written by <see cref="AuditInterceptor"/> in the same
/// transaction as the change itself, so the log can't miss a change or record one that was rolled back.
/// The running API may only insert and read entries, never change or delete them.
/// </summary>
public sealed class AuditEntry
{
    /// <summary>Ascending in insertion order; the log is read newest first by this key.</summary>
    public long Id { get; set; }

    public Guid TenantId { get; set; }

    public DateTimeOffset OccurredAt { get; set; }

    /// <summary>Who made the change. Snapshot of the login name, so the entry stays readable if the user leaves.</summary>
    public Guid? UserId { get; set; }

    public string? UserName { get; set; }

    /// <summary>The record as users know it: "Customer", "Product", "Invoice", "Company".</summary>
    public string EntityType { get; set; } = string.Empty;

    public Guid EntityId { get; set; }

    /// <summary>How the record was called at the time, e.g. "C-00012 Acme GmbH" or "RE-2026-0004".</summary>
    public string? EntityLabel { get; set; }

    /// <summary>The part of the record that changed ("Contact", "Line", "Payment", "Document"), or null for the record itself.</summary>
    public string? Part { get; set; }

    public Guid? PartId { get; set; }

    /// <summary>"Created", "Updated" or "Deleted".</summary>
    public string Action { get; set; } = string.Empty;

    /// <summary>JSON array of <see cref="AuditChange"/>: the fields that changed, with old and new value.</summary>
    public string Changes { get; set; } = "[]";
}

/// <summary>One changed field. Values are formatted invariantly (numbers with '.', dates ISO 8601); null when empty.</summary>
public sealed record AuditChange(string Field, string? Old, string? New);
