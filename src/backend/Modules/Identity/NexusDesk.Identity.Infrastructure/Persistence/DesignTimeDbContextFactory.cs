using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using NexusDesk.Persistence;

namespace NexusDesk.Identity.Infrastructure.Persistence;

/// <summary>
/// Used only by `dotnet ef migrations add`. Generating a migration never connects to the database,
/// so no real connection string is needed here.
/// </summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<IdentityModuleDbContext>
{
    public IdentityModuleDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<IdentityModuleDbContext>();
        IdentityModule.ConfigureDbContext(options, "Host=localhost;Database=design_time_only");
        return new IdentityModuleDbContext(options.Options, new NoCurrentUser());
    }
}
