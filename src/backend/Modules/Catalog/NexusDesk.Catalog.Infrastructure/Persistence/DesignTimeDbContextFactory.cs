using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using NexusDesk.Persistence;

namespace NexusDesk.Catalog.Infrastructure.Persistence;

/// <summary>Used only by `dotnet ef migrations add`; never connects to a database.</summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<CatalogDbContext>
{
    public CatalogDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<CatalogDbContext>();
        CatalogModule.ConfigureDbContext(options, "Host=localhost;Database=design_time_only");
        return new CatalogDbContext(options.Options, new NoCurrentUser());
    }
}
