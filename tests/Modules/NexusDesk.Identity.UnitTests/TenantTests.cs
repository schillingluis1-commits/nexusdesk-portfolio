using NexusDesk.Identity.Core.Domain;
using NexusDesk.SharedKernel.Domain;

namespace NexusDesk.Identity.UnitTests;

public class TenantTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);

    private static Tenant CreateTenant(UserId owner) => Tenant.Create("Acme GmbH", "acme-gmbh", owner, Now).Value;

    [Fact]
    public void Create_MakesTheCreatorOwner()
    {
        var owner = UserId.New();

        var tenant = CreateTenant(owner);

        var membership = Assert.Single(tenant.Memberships);
        Assert.Equal(owner, membership.UserId);
        Assert.Equal(TenantRole.Owner, membership.Role);
        Assert.Equal(tenant.Id, membership.TenantId);
        Assert.Equal("EUR", tenant.DefaultCurrency);
    }

    [Fact]
    public void Create_TrimsName()
    {
        var tenant = Tenant.Create("  Acme GmbH  ", "acme-gmbh", UserId.New(), Now).Value;

        Assert.Equal("Acme GmbH", tenant.Name);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithoutName_Fails(string? name)
    {
        var result = Tenant.Create(name, "slug", UserId.New(), Now);

        Assert.Equal(IdentityErrors.OrganizationNameRequired, result.Error);
    }

    [Fact]
    public void Create_WithTooLongName_Fails()
    {
        var result = Tenant.Create(new string('a', Tenant.NameMaxLength + 1), "slug", UserId.New(), Now);

        Assert.Equal(IdentityErrors.OrganizationNameTooLong, result.Error);
    }

    [Fact]
    public void AddMember_Twice_Fails()
    {
        var tenant = CreateTenant(UserId.New());
        var member = UserId.New();
        tenant.AddMember(member, TenantRole.Member, Now);

        var result = tenant.AddMember(member, TenantRole.Admin, Now);

        Assert.Equal(IdentityErrors.AlreadyMember, result.Error);
        Assert.Equal(TenantRole.Member, tenant.RoleOf(member));
    }

    [Fact]
    public void ChangeRole_DemotingTheLastOwner_Fails()
    {
        var owner = UserId.New();
        var tenant = CreateTenant(owner);

        var result = tenant.ChangeRole(owner, TenantRole.Admin);

        Assert.Equal(IdentityErrors.LastOwner, result.Error);
        Assert.Equal(TenantRole.Owner, tenant.RoleOf(owner));
    }

    [Fact]
    public void ChangeRole_DemotingAnOwner_WhenAnotherOwnerExists_Succeeds()
    {
        var owner = UserId.New();
        var secondOwner = UserId.New();
        var tenant = CreateTenant(owner);
        tenant.AddMember(secondOwner, TenantRole.Owner, Now);

        var result = tenant.ChangeRole(owner, TenantRole.Member);

        Assert.True(result.IsSuccess);
        Assert.Equal(TenantRole.Member, tenant.RoleOf(owner));
    }

    [Fact]
    public void RemoveMember_TheLastOwner_Fails()
    {
        var owner = UserId.New();
        var tenant = CreateTenant(owner);

        Assert.Equal(IdentityErrors.LastOwner, tenant.RemoveMember(owner).Error);
        Assert.Single(tenant.Memberships);
    }

    [Fact]
    public void RemoveMember_ARegularMember_Succeeds()
    {
        var tenant = CreateTenant(UserId.New());
        var member = UserId.New();
        tenant.AddMember(member, TenantRole.Member, Now);

        Assert.True(tenant.RemoveMember(member).IsSuccess);
        Assert.Null(tenant.RoleOf(member));
    }

    [Fact]
    public void ChangeRole_OfANonMember_Fails()
    {
        var tenant = CreateTenant(UserId.New());

        Assert.Equal(IdentityErrors.NotAMember, tenant.ChangeRole(UserId.New(), TenantRole.Admin).Error);
    }
}
