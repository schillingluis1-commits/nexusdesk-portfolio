using Microsoft.EntityFrameworkCore;

namespace NexusDesk.Persistence.Auditing;

/// <summary>
/// Maps <see cref="AuditEntry"/> to <c>audit.entries</c>. Every audited module maps it so its DbContext can insert
/// entries in its own transaction; only the Audit module owns the table (creates it in its migrations).
/// </summary>
public static class AuditLogModel
{
    public const string Schema = "audit";
    public const string Table = "entries";

    public static void MapAuditEntries(this ModelBuilder modelBuilder, bool ownsTable = false)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.Entity<AuditEntry>(entry =>
        {
            entry.ToTable(Table, Schema, table =>
            {
                if (!ownsTable)
                {
                    table.ExcludeFromMigrations();
                }

                table.HasCheckConstraint("ck_entries_action", "action IN ('Created', 'Updated', 'Deleted')");
            });
            entry.HasKey(e => e.Id);
            entry.Property(e => e.Id).UseIdentityAlwaysColumn();
            entry.Property(e => e.UserName).HasMaxLength(256);
            entry.Property(e => e.EntityType).HasMaxLength(30);
            entry.Property(e => e.EntityLabel).HasMaxLength(250);
            entry.Property(e => e.Part).HasMaxLength(30);
            entry.Property(e => e.Action).HasMaxLength(10);
            entry.Property(e => e.Changes).HasColumnType("jsonb");

            // History of one record, newest first; and the whole organization's log, newest first.
            entry.HasIndex(e => new { e.TenantId, e.EntityType, e.EntityId, e.Id }).HasDatabaseName("ix_entries_record");
            entry.HasIndex(e => new { e.TenantId, e.Id }).HasDatabaseName("ix_entries_tenant");
        });
    }
}
