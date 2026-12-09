using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace NexusDesk.IntegrationTests.Infrastructure;

/// <summary>Boots the real API in-memory, pointed at the given database.</summary>
public sealed class NexusDeskApiFactory(string connectionString, IReadOnlyDictionary<string, string>? settings = null)
    : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Postgres", connectionString);

        // All test clients share one "IP"; high limits keep the rate limiters out of unrelated tests.
        builder.UseSetting("RateLimiting:AuthenticationPermitsPerMinute", "100000");
        builder.UseSetting("RateLimiting:ApiPermitsPerMinute", "100000");
        builder.UseSetting("RateLimiting:DocumentPermitsPerMinute", "100000");

        foreach (var (key, value) in settings ?? new Dictionary<string, string>())
        {
            builder.UseSetting(key, value);
        }
    }
}
