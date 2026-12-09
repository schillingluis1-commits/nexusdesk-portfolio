namespace NexusDesk.Audit.Infrastructure.Endpoints;

/// <summary>One page of the audit log, newest first. Pass <c>nextCursor</c> as <c>cursor</c> for the next page.</summary>
public sealed record AuditLogResponse(IReadOnlyList<AuditEntryResponse> Items, string? NextCursor);

/// <summary>
/// One change. <c>entityType</c>: Customer, Product, Invoice or Company. <c>part</c>: the changed part of the record
/// (Contact, Line, Payment, Document, Member) or null for the record itself. <c>action</c>: Created, Updated or Deleted.
/// </summary>
public sealed record AuditEntryResponse(
    long Id,
    DateTimeOffset OccurredAt,
    string? UserName,
    string EntityType,
    Guid EntityId,
    string? EntityLabel,
    string? Part,
    string Action,
    IReadOnlyList<AuditChangeResponse> Changes);

/// <summary>A changed field with its value before and after, formatted invariantly (null = empty).</summary>
public sealed record AuditChangeResponse(string Field, string? Old, string? New);
