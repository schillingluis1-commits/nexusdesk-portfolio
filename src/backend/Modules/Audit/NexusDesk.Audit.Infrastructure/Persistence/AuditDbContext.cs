using Microsoft.EntityFrameworkCore;
using NexusDesk.Persistence.Auditing;
using NexusDesk.SharedKernel.Application;

namespace NexusDesk.Audit.Infrastructure.Persistence;

/// <summary>The Audit module's database context: schema "audit" with the log entries every module writes.</summary>
public sealed class AuditDbContext(DbContextOptions<AuditDbContext> options, ICurrentUser currentUser) : DbContext(options)
{
    public DbSet<AuditEntry> Entries => Set<AuditEntry>();

    /// <summary>Tenant of the current request, evaluated per query; anonymous requests match no rows.</summary>
    private Guid CurrentTenantId => currentUser.TenantId?.Value ?? Guid.Empty;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(AuditLogModel.Schema);
        modelBuilder.MapAuditEntries(ownsTable: true);
        modelBuilder.Entity<AuditEntry>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
    }
}
