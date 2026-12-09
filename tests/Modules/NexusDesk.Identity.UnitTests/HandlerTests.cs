using NexusDesk.Identity.Core.Application;
using NexusDesk.Identity.Core.Domain;
using NexusDesk.SharedKernel.Domain;
using NexusDesk.SharedKernel.Results;

namespace NexusDesk.Identity.UnitTests;

public class RegisterTenantHandlerTests
{
    private readonly FakeUserAccounts _accounts = new();
    private readonly FakeTenants _tenants = new();
    private readonly FakeUnitOfWork _unitOfWork = new();

    private RegisterTenantHandler Handler => new(_accounts, _tenants, _unitOfWork, TimeProvider.System);

    private static RegisterTenantCommand Valid() => new("Acme GmbH", "Ada Lovelace", "ada@example.com", "correct horse battery");

    [Fact]
    public async Task ValidInput_CreatesAccountAndTenantInOneTransaction()
    {
        var result = await Handler.HandleAsync(Valid(), TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
        Assert.Equal(TenantRole.Owner, result.Value.Role);
        var tenant = Assert.Single(_tenants.Added);
        Assert.Equal(result.Value.TenantId, tenant.Id);
        Assert.Equal(result.Value.UserId, _accounts.Created.Single());
        Assert.True(_unitOfWork.Committed);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-an-email")]
    [InlineData("Ada <ada@example.com>")]
    [InlineData("ada@localhost")]
    public async Task InvalidEmail_FailsWithoutTouchingTheDatabase(string email)
    {
        var result = await Handler.HandleAsync(Valid() with { Email = email }, TestContext.Current.CancellationToken);

        Assert.Equal(IdentityErrors.EmailInvalid, result.Error);
        Assert.Empty(_accounts.Created);
        Assert.False(_unitOfWork.Started);
    }

    [Fact]
    public async Task MissingDisplayName_Fails()
    {
        var result = await Handler.HandleAsync(Valid() with { DisplayName = " " }, TestContext.Current.CancellationToken);

        Assert.Equal(IdentityErrors.DisplayNameRequired, result.Error);
    }

    [Fact]
    public async Task AccountCreationFailure_RollsBackAndCreatesNoTenant()
    {
        _accounts.CreateResult = IdentityErrors.EmailTaken;

        var result = await Handler.HandleAsync(Valid(), TestContext.Current.CancellationToken);

        Assert.Equal(IdentityErrors.EmailTaken, result.Error);
        Assert.Empty(_tenants.Added);
        Assert.False(_unitOfWork.Committed);
    }

    [Fact]
    public async Task TakenSlug_GetsASuffix()
    {
        _tenants.ExistingSlugs.Add("acme-gmbh");

        await Handler.HandleAsync(Valid(), TestContext.Current.CancellationToken);

        Assert.StartsWith("acme-gmbh-", _tenants.Added.Single().Slug, StringComparison.Ordinal);
    }
}

public class LoginHandlerTests
{
    private readonly FakeUserAccounts _accounts = new();
    private readonly FakeTenants _tenants = new();

    [Fact]
    public async Task UserWithoutMembership_IsForbidden()
    {
        _accounts.VerifyResult = UserId.New();

        var result = await new LoginHandler(_accounts, _tenants).HandleAsync(new LoginCommand("a@b.de", "pw"), TestContext.Current.CancellationToken);

        Assert.Equal(IdentityErrors.NoMembership, result.Error);
    }

    [Fact]
    public async Task UserWithMemberships_GetsSessionForTheFirstTenant()
    {
        var user = UserId.New();
        _accounts.VerifyResult = user;
        var first = Tenant.Create("First", "first", user, DateTimeOffset.UtcNow.AddDays(-2)).Value;
        var second = Tenant.Create("Second", "second", user, DateTimeOffset.UtcNow).Value;
        _tenants.MembershipsOfUser.AddRange([first.Memberships.Single(), second.Memberships.Single()]);

        var result = await new LoginHandler(_accounts, _tenants).HandleAsync(new LoginCommand("a@b.de", "pw"), TestContext.Current.CancellationToken);

        Assert.Equal(new SessionInfo(user, first.Id, TenantRole.Owner), result.Value);
    }

    [Theory]
    [InlineData(null, "pw")]
    [InlineData("a@b.de", "")]
    public async Task MissingCredentials_AreInvalid(string? email, string password)
    {
        var result = await new LoginHandler(_accounts, _tenants).HandleAsync(new LoginCommand(email, password), TestContext.Current.CancellationToken);

        Assert.Equal(IdentityErrors.InvalidCredentials, result.Error);
    }
}

// ---- Hand-written fakes: simpler and more readable than a mocking library for ports this small. ----

internal sealed class FakeUserAccounts : IUserAccounts
{
    public List<UserId> Created { get; } = [];

    public Result CreateResult { get; set; } = Result.Success();

    public Result<UserId> VerifyResult { get; set; } = IdentityErrors.InvalidCredentials;

    public Task<Result> CreateAsync(UserId id, string email, string password, string displayName, CancellationToken cancellationToken)
    {
        if (CreateResult.IsSuccess)
        {
            Created.Add(id);
        }

        return Task.FromResult(CreateResult);
    }

    public Task<Result<UserId>> VerifyPasswordAsync(string email, string password, CancellationToken cancellationToken) =>
        Task.FromResult(VerifyResult);
}

internal sealed class FakeTenants : ITenantRepository
{
    public List<Tenant> Added { get; } = [];

    public HashSet<string> ExistingSlugs { get; } = [];

    public List<Membership> MembershipsOfUser { get; } = [];

    public Task<bool> SlugExistsAsync(string slug, CancellationToken cancellationToken) => Task.FromResult(ExistingSlugs.Contains(slug));

    public void Add(Tenant tenant) => Added.Add(tenant);

    public Tenant? Stored { get; set; }

    public uint? LastExpectedVersion { get; private set; }

    public Task<Result<Tenant>> GetForUpdateAsync(TenantId tenantId, uint expectedVersion, CancellationToken cancellationToken)
    {
        LastExpectedVersion = expectedVersion;
        return Task.FromResult<Result<Tenant>>(Stored ?? throw new InvalidOperationException("No tenant stored."));
    }

    public Task<IReadOnlyList<Membership>> GetMembershipsOfUserAsync(UserId userId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Membership>>(MembershipsOfUser);
}

internal sealed class FakeUnitOfWork : IIdentityUnitOfWork
{
    public bool Started { get; private set; }

    public bool Committed { get; private set; }

    public async Task<TResult> ExecuteInTransactionAsync<TResult>(Func<CancellationToken, Task<TResult>> work, CancellationToken cancellationToken)
        where TResult : Result
    {
        Started = true;
        var result = await work(cancellationToken);
        Committed = result.IsSuccess;
        return result;
    }

    public Task<Result> SaveChangesAsync(CancellationToken cancellationToken) => Task.FromResult(Result.Success());
}
