using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using NexusDesk.Persistence;

namespace NexusDesk.Billing.Infrastructure.Persistence;

/// <summary>Used only by `dotnet ef migrations add`; never connects to a database.</summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<BillingDbContext>
{
    public BillingDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<BillingDbContext>();
        BillingModule.ConfigureDbContext(options, "Host=localhost;Database=design_time_only");
        return new BillingDbContext(options.Options, new NoCurrentUser());
    }
}
