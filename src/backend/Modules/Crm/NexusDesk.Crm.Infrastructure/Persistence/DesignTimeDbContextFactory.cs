using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using NexusDesk.Persistence;

namespace NexusDesk.Crm.Infrastructure.Persistence;

/// <summary>Used only by `dotnet ef migrations add`; never connects to a database.</summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<CrmDbContext>
{
    public CrmDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<CrmDbContext>();
        CrmModule.ConfigureDbContext(options, "Host=localhost;Database=design_time_only");
        return new CrmDbContext(options.Options, new NoCurrentUser());
    }
}
