using NexusDesk.Crm.Core.Application;
using NexusDesk.Crm.Core.Domain;
using NexusDesk.SharedKernel.Application;
using NexusDesk.SharedKernel.Domain;
using NexusDesk.SharedKernel.Results;

namespace NexusDesk.Crm.UnitTests;

public class CustomerCommandsTests
{
    private static readonly CustomerInput ValidInput = new("Company", "Acme GmbH", null, null, null, null, null, "Berlin", "DE");

    private readonly FakeRepository _repository = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly TenantId _tenant = TenantId.New();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private CustomerCommands Commands() =>
        new(_repository, new FakeNumbers(), _unitOfWork, new FakeUser(_tenant), TimeProvider.System);

    [Fact]
    public async Task Create_AssignsNumberAndTenant_AndSaves()
    {
        var result = await Commands().CreateAsync(ValidInput, Ct);

        var customer = Assert.Single(_repository.Added);
        Assert.Equal(result.Value, customer.Id);
        Assert.Equal(_tenant, customer.TenantId);
        Assert.Equal("C-00042", customer.Number);
        Assert.Equal("Berlin", customer.BillingAddress.City);
        Assert.Equal(1, _unitOfWork.Saves);
    }

    [Fact]
    public async Task Create_WithInvalidInput_TouchesNothing()
    {
        var result = await Commands().CreateAsync(ValidInput with { Name = " " }, Ct);

        Assert.Equal(CrmErrors.NameRequired, result.Error);
        Assert.Empty(_repository.Added);
        Assert.Equal(0, _unitOfWork.Saves);
        Assert.Equal(0, _repository.Loads);
    }

    [Fact]
    public async Task Update_OfUnknownCustomer_IsNotFound()
    {
        var result = await Commands().UpdateAsync(CustomerId.New(), 1, ValidInput, Ct);

        Assert.Equal(CrmErrors.CustomerNotFound, result.Error);
        Assert.Equal(0, _unitOfWork.Saves);
    }

    [Fact]
    public async Task Update_PassesTheExpectedVersionToTheRepository()
    {
        var customer = Customer.Create(_tenant, "C-00001", TestData.Details(), TestData.Now);
        _repository.Stored = customer;

        var result = await Commands().UpdateAsync(customer.Id, 7, ValidInput with { Name = "Acme AG" }, Ct);

        Assert.True(result.IsSuccess);
        Assert.Equal(7u, _repository.LastExpectedVersion);
        Assert.Equal("Acme AG", customer.Name);
        Assert.Equal(1, _unitOfWork.Saves);
    }

    [Fact]
    public async Task AFailingDomainRule_IsNotSaved()
    {
        var customer = Customer.Create(_tenant, "C-00001", TestData.Details(), TestData.Now);
        customer.Archive(TestData.Now);
        _repository.Stored = customer;

        var result = await Commands().UpdateAsync(customer.Id, 1, ValidInput, Ct);

        Assert.Equal(CrmErrors.CustomerArchived, result.Error);
        Assert.Equal(0, _unitOfWork.Saves);
    }

    [Fact]
    public async Task AddContact_ReturnsTheNewContactId()
    {
        var customer = Customer.Create(_tenant, "C-00001", TestData.Details(), TestData.Now);
        _repository.Stored = customer;

        var result = await Commands().AddContactAsync(customer.Id, null, new ContactInput("Jane", "Doe", null, null, null, true), Ct);

        Assert.Equal(result.Value, Assert.Single(customer.Contacts).Id);
    }

    [Fact]
    public async Task ConcurrentSave_IsReported()
    {
        var customer = Customer.Create(_tenant, "C-00001", TestData.Details(), TestData.Now);
        _repository.Stored = customer;
        _unitOfWork.Outcome = CrmErrors.CustomerModified;

        var result = await Commands().ArchiveAsync(customer.Id, null, Ct);

        Assert.Equal(CrmErrors.CustomerModified, result.Error);
    }

    private sealed class FakeRepository : ICustomerRepository
    {
        public List<Customer> Added { get; } = [];

        public Customer? Stored { get; set; }

        public uint? LastExpectedVersion { get; private set; }

        public int Loads { get; private set; }

        public Task<Result<Customer>> GetForUpdateAsync(CustomerId id, uint? expectedVersion, CancellationToken cancellationToken)
        {
            Loads++;
            LastExpectedVersion = expectedVersion;
            return Task.FromResult<Result<Customer>>(Stored is not null && Stored.Id == id ? Stored : CrmErrors.CustomerNotFound);
        }

        public void Add(Customer customer) => Added.Add(customer);
    }

    private sealed class FakeNumbers : ICustomerNumbers
    {
        public Task<string> NextAsync(TenantId tenantId, CancellationToken cancellationToken) => Task.FromResult("C-00042");
    }

    private sealed class FakeUnitOfWork : ICrmUnitOfWork
    {
        public int Saves { get; private set; }

        public Result Outcome { get; set; } = Result.Success();

        public Task<Result> SaveChangesAsync(CancellationToken cancellationToken)
        {
            Saves++;
            return Task.FromResult(Outcome);
        }
    }

    private sealed class FakeUser(TenantId tenant) : ICurrentUser
    {
        public UserId? UserId => SharedKernel.Domain.UserId.New();

        public string? UserName => null;


        public TenantId? TenantId => tenant;
    }
}
