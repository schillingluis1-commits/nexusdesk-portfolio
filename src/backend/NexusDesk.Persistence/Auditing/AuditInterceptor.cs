using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Metadata;
using NexusDesk.SharedKernel.Application;

namespace NexusDesk.Persistence.Auditing;

/// <summary>
/// Writes an <see cref="AuditEntry"/> for every created, changed or deleted audited entity, right before EF Core saves.
/// The entries are saved together with the change (same transaction). Recording happens in one place instead of in
/// every command, so a new use case can't forget it.
/// </summary>
/// <remarks>
/// Only changes made by a signed-in user in a tenant are recorded: the only other writer is registration, which
/// creates the tenant itself. Not recorded: ids, foreign keys, the tenant, timestamps, row versions, generated columns and binary
/// content (stored PDFs are identified by their SHA-256 instead).
/// </remarks>
public sealed class AuditInterceptor(ICurrentUser currentUser, TimeProvider timeProvider) : SaveChangesInterceptor
{
    private static readonly HashSet<string> SkippedProperties = ["TenantId", "CreatedAt", "UpdatedAt"];

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        Record(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        Record(eventData.Context);
        return ValueTask.FromResult(result);
    }

    private void Record(DbContext? context)
    {
        if (context is not IAuditedContext audited || currentUser.TenantId is not { } tenantId)
        {
            return;
        }

        context.ChangeTracker.DetectChanges();
        var tracked = context.ChangeTracker.Entries().ToList();

        // A previous SaveChanges on this context failed: its entries are recorded again below, from the current state.
        foreach (var pending in tracked.Where(e => e is { Entity: AuditEntry, State: EntityState.Added }))
        {
            pending.State = EntityState.Detached;
        }

        var roots = tracked
            .Select(e => (Entry: e, Target: audited.AuditMap.Find(e.Entity.GetType())))
            .Where(x => x.Target is { Part: null })
            .ToDictionary(x => (x.Target!.EntityType, x.Target.EntityId(x.Entry.Entity)), x => x.Target!.Label!(x.Entry.Entity));

        var now = timeProvider.GetUtcNow();
        var entries = new List<AuditEntry>();
        foreach (var entry in tracked)
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted)
                || audited.AuditMap.Find(entry.Entity.GetType()) is not { } target)
            {
                continue;
            }

            var changes = new List<AuditChange>();
            CollectChanges(entry.Properties, entry.ComplexProperties, string.Empty, entry.State, changes);
            if (entry.State == EntityState.Modified && changes.Count == 0)
            {
                continue; // e.g. only the root's updated_at moved because a part changed
            }

            var entityId = target.EntityId(entry.Entity);
            entries.Add(new AuditEntry
            {
                TenantId = tenantId.Value,
                OccurredAt = now,
                UserId = currentUser.UserId?.Value,
                UserName = Truncate(currentUser.UserName, 256),
                EntityType = target.EntityType,
                EntityId = entityId,
                EntityLabel = Truncate(roots.GetValueOrDefault((target.EntityType, entityId)), 250),
                Part = target.Part,
                PartId = target.PartId(entry.Entity),
                Action = entry.State switch
                {
                    EntityState.Added => "Created",
                    EntityState.Deleted => "Deleted",
                    _ => "Updated",
                },
                Changes = JsonSerializer.Serialize(changes, JsonSerializerOptions.Web),
            });
        }

        context.AddRange(entries);
    }

    private static void CollectChanges(
        IEnumerable<PropertyEntry> properties,
        IEnumerable<ComplexPropertyEntry> complexProperties,
        string prefix,
        EntityState state,
        List<AuditChange> changes)
    {
        foreach (var property in properties)
        {
            if (IsSkipped(property.Metadata))
            {
                continue;
            }

            var original = state == EntityState.Added ? null : property.OriginalValue;
            var current = state == EntityState.Deleted ? null : property.CurrentValue;
            if (Equals(original, current) || (state == EntityState.Modified && !property.IsModified))
            {
                continue;
            }

            changes.Add(new AuditChange(prefix + JsonNamingPolicy.CamelCase.ConvertName(property.Metadata.Name),
                Format(property.Metadata, original), Format(property.Metadata, current)));
        }

        foreach (var complex in complexProperties)
        {
            CollectChanges(complex.Properties, complex.ComplexProperties,
                prefix + JsonNamingPolicy.CamelCase.ConvertName(complex.Metadata.Name) + ".", state, changes);
        }
    }

    private static bool IsSkipped(IProperty property) =>
        (property.IsPrimaryKey() && property.DeclaringType.ContainingEntityType.FindPrimaryKey()!.Properties.Count == 1)
        || property.IsForeignKey()
        || property.IsConcurrencyToken
        || property.ValueGenerated is ValueGenerated.OnAddOrUpdate or ValueGenerated.OnUpdate
        || property.ClrType == typeof(byte[])
        || SkippedProperties.Contains(property.Name);

    /// <summary>The value as the database stores it (typed ids → Guid, enums → name), formatted invariantly.</summary>
    private static string? Format(IProperty property, object? value)
    {
        if (value is not null && property.GetTypeMapping().Converter is { } converter)
        {
            value = converter.ConvertToProvider(value);
        }

        return value switch
        {
            null => null,
            string text => text,
            bool flag => flag ? "true" : "false",
            decimal number => (number / 1.000000000000000000000000000000000m).ToString(CultureInfo.InvariantCulture), // 12.5000 → 12.5
            DateOnly date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            DateTimeOffset time => time.ToString("O", CultureInfo.InvariantCulture),
            DateTime time => time.ToString("O", CultureInfo.InvariantCulture),
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString(),
        };
    }

    private static string? Truncate(string? value, int maxLength) =>
        value is { Length: > 0 } && value.Length > maxLength ? value[..maxLength] : value;
}
