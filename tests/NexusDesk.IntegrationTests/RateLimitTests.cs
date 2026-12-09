using System.Net;
using System.Net.Http.Json;
using NexusDesk.IntegrationTests.Infrastructure;

namespace NexusDesk.IntegrationTests;

public sealed class RateLimitTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Login_BeyondThePermitLimit_Returns429()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new NexusDeskApiFactory(postgres.ConnectionString, new Dictionary<string, string>
        {
            ["RateLimiting:AuthenticationPermitsPerMinute"] = "2",
        });
        using var client = await ApiClient.CreateAsync(factory, ct);
        var credentials = new { email = "nobody@example.com", password = "wrong password!!" };

        using var first = await client.PostAsync("/api/v1/auth/login", credentials, ct);
        using var second = await client.PostAsync("/api/v1/auth/login", credentials, ct);
        using var third = await client.PostAsync("/api/v1/auth/login", credentials, ct);

        Assert.Equal(HttpStatusCode.Unauthorized, first.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, second.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, third.StatusCode);
    }

    [Fact]
    public async Task ApiRequests_BeyondThePermitLimit_Return429ProblemWithRetryAfter()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new NexusDeskApiFactory(postgres.ConnectionString, new Dictionary<string, string>
        {
            ["RateLimiting:ApiPermitsPerMinute"] = "3",
        });
        using var client = await ApiClient.CreateAsync(factory, ct);
        await client.RegisterAsync("Busy GmbH", ct); // the CSRF token request and the registration count as anonymous

        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 4; i++)
        {
            using var response = await client.Http.GetAsync("/api/v1/customers", ct);
            statuses.Add(response.StatusCode);
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                Assert.True(response.Headers.RetryAfter?.Delta > TimeSpan.Zero);
                Assert.Equal("RateLimit.Exceeded", (await response.Content.ReadFromJsonAsync<ProblemDto>(ct))!.Code);
            }
        }

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.TooManyRequests], statuses);
    }

    [Fact]
    public async Task ApiLimit_CountsPerUser()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new NexusDeskApiFactory(postgres.ConnectionString, new Dictionary<string, string>
        {
            // Room for both registrations, which count against the shared test "IP" while still anonymous.
            ["RateLimiting:ApiPermitsPerMinute"] = "5",
        });
        using var alice = await ApiClient.CreateAsync(factory, ct);
        using var bob = await ApiClient.CreateAsync(factory, ct);
        await alice.RegisterAsync("Alice Limit", ct);
        await bob.RegisterAsync("Bob Limit", ct);
        for (var i = 0; i < 5; i++)
        {
            using var _ = await alice.Http.GetAsync("/api/v1/customers", ct);
        }

        using var alicesRequest = await alice.Http.GetAsync("/api/v1/customers", ct);
        using var bobsRequest = await bob.Http.GetAsync("/api/v1/customers", ct);

        Assert.Equal(HttpStatusCode.TooManyRequests, alicesRequest.StatusCode);
        Assert.Equal(HttpStatusCode.OK, bobsRequest.StatusCode);
    }

    [Fact]
    public async Task DocumentDownloads_HaveTheirOwnLowerLimit()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new NexusDeskApiFactory(postgres.ConnectionString, new Dictionary<string, string>
        {
            ["RateLimiting:DocumentPermitsPerMinute"] = "1",
        });
        using var client = await ApiClient.CreateAsync(factory, ct);
        await client.RegisterAsync("Documents GmbH", ct);
        var customer = await client.CreateBillableCustomerAsync("Kunde AG", ct);
        var draft = await client.CreateDraftAsync(customer.Id, ct);

        using var first = await client.Http.GetAsync($"/api/v1/invoices/{draft.Id}/pdf", ct);
        using var second = await client.Http.GetAsync($"/api/v1/invoices/{draft.Id}/pdf", ct);
        using var other = await client.Http.GetAsync($"/api/v1/invoices/{draft.Id}", ct);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, second.StatusCode);
        Assert.Equal(HttpStatusCode.OK, other.StatusCode);
    }
}
