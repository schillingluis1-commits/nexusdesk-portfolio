using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NexusDesk.Audit.Infrastructure.Persistence;
using NexusDesk.Http;
using NexusDesk.Persistence.Auditing;
using NexusDesk.SharedKernel.Results;

namespace NexusDesk.Audit.Infrastructure.Endpoints;

/// <summary>Read side of the audit log: newest first, keyset-paginated by entry id; tenant query filter applies.</summary>
internal sealed class AuditQueries(AuditDbContext db)
{
    public static readonly string[] EntityTypes = ["Customer", "Product", "Invoice", "Company"];

    public static readonly Error EntityTypeInvalid =
        Error.Validation("Audit.EntityType.Invalid", "Entity type must be one of: " + string.Join(", ", EntityTypes) + ".");

    public static readonly Error EntityIdWithoutType =
        Error.Validation("Audit.EntityId.TypeRequired", "Filtering by entity id needs the entity type as well.");

    public static readonly Error CursorInvalid =
        Error.Validation("Audit.Cursor.Invalid", "The page cursor is invalid. Start again from the first page.");

    public async Task<Result<AuditLogResponse>> ListAsync(
        string? entityType, Guid? entityId, string? cursor, int? limit, CancellationToken cancellationToken)
    {
        var query = db.Entries.AsNoTracking();

        if (entityType is not null)
        {
            var type = EntityTypes.FirstOrDefault(t => t.Equals(entityType, StringComparison.OrdinalIgnoreCase));
            if (type is null)
            {
                return EntityTypeInvalid;
            }

            query = query.Where(e => e.EntityType == type);
        }

        if (entityId is { } id)
        {
            if (entityType is null)
            {
                return EntityIdWithoutType;
            }

            query = query.Where(e => e.EntityId == id);
        }

        if (cursor is not null)
        {
            if (ListQueries.DecodeCursor<Cursor>(cursor) is not { Id: > 0 } after)
            {
                return CursorInvalid;
            }

            query = query.Where(e => e.Id < after.Id);
        }

        var pageSize = ListQueries.PageSize(limit);
        var rows = await query.OrderByDescending(e => e.Id).Take(pageSize + 1).ToListAsync(cancellationToken);

        var page = rows.Take(pageSize).ToList();
        var nextCursor = rows.Count > pageSize ? ListQueries.EncodeCursor(new Cursor(page[^1].Id)) : null;

        return new AuditLogResponse(page.Select(ToResponse).ToList(), nextCursor);
    }

    private static AuditEntryResponse ToResponse(AuditEntry entry) =>
        new(entry.Id, entry.OccurredAt, entry.UserName, entry.EntityType, entry.EntityId, entry.EntityLabel, entry.Part, entry.Action,
            (JsonSerializer.Deserialize<List<AuditChange>>(entry.Changes, JsonSerializerOptions.Web) ?? [])
                .Select(c => new AuditChangeResponse(c.Field, c.Old, c.New))
                .ToList());

    private sealed record Cursor(long Id);
}
