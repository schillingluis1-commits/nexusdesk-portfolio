using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using NexusDesk.Persistence;

namespace NexusDesk.Audit.Infrastructure.Persistence;

/// <summary>Used only by `dotnet ef migrations add`; never connects to a database.</summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AuditDbContext>
{
    public AuditDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<AuditDbContext>();
        AuditModule.ConfigureDbContext(options, "Host=localhost;Database=design_time_only");
        return new AuditDbContext(options.Options, new NoCurrentUser());
    }
}
