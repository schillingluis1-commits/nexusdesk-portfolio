using NexusDesk.Billing.Core.Application;
using NexusDesk.Billing.Core.Domain;
using NexusDesk.Catalog.Contracts;
using NexusDesk.Crm.Contracts;
using NexusDesk.Identity.Contracts;
using NexusDesk.SharedKernel.Application;
using NexusDesk.SharedKernel.Domain;
using NexusDesk.SharedKernel.Results;

namespace NexusDesk.Billing.UnitTests;

public class InvoiceCommandsTests
{
    private static readonly CustomerInfo Customer =
        new(Guid.NewGuid(), "C-00001", "Company", "Acme GmbH", null, null, "Hauptstr. 1", "10115", "Berlin", "DE", "de", true);

    private static readonly ProductInfo Product =
        new(Guid.NewGuid(), "CONS-1", "Consulting", "Senior level", "HUR", 120m, "EUR", 19m, true);

    private static readonly CompanyInfo Company =
        new("Demo GmbH", "EUR", "Marktplatz 2", "20095", "Hamburg", "DE", "DE123456789", null, null, null, null, null, null, false);

    private readonly FakeRepository _repository = new();
    private readonly FakeNumbers _numbers = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly Dictionary<Guid, CustomerInfo> _customers = new() { [Customer.Id] = Customer };
    private readonly Dictionary<Guid, ProductInfo> _products = new() { [Product.Id] = Product };
    private CompanyInfo _company = Company;
    private readonly TenantId _tenant = TenantId.New();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public InvoiceCommandsTests() => _numbers.UnitOfWork = _unitOfWork;

    private InvoiceCommands Commands() => new(
        _repository, _numbers, _unitOfWork, new FakeCustomers(_customers), new FakeProducts(_products), new FakeCompany(() => _company),
        new FakeUser(_tenant), TimeProvider.System);

    private async Task<Invoice> DraftAsync()
    {
        var id = (await Commands().CreateDraftAsync(Customer.Id, Ct)).Value;
        return _repository.Stored.Single(i => i.Id == id);
    }

    [Fact]
    public async Task CreateDraft_CopiesTheCustomer_InTheCompanyCurrency()
    {
        _company = Company with { DefaultCurrency = "CHF" };

        var invoice = await DraftAsync();

        Assert.Equal(_tenant, invoice.TenantId);
        Assert.Equal("CHF", invoice.Currency);
        Assert.Equal(Customer.Id, invoice.CustomerId);
        Assert.Equal("Acme GmbH", invoice.Recipient.Name);
        Assert.Equal("C-00001", invoice.Recipient.CustomerNumber);
    }

    [Fact]
    public async Task CreateDraft_RequiresAnActiveCustomer()
    {
        _customers[Customer.Id] = Customer with { IsActive = false };

        Assert.Equal(BillingErrors.CustomerNotFound, (await Commands().CreateDraftAsync(Guid.NewGuid(), Ct)).Error);
        Assert.Equal(BillingErrors.CustomerNotFound, (await Commands().CreateDraftAsync(null, Ct)).Error);
        Assert.Equal(BillingErrors.CustomerArchived, (await Commands().CreateDraftAsync(Customer.Id, Ct)).Error);
        Assert.Empty(_repository.Stored);
    }

    [Fact]
    public async Task ProductLines_TakeEmptyFieldsFromTheProduct()
    {
        var invoice = await DraftAsync();

        await Commands().AddLineAsync(invoice.Id, null, new LineInput(Product.Id, null, 2m, null, null, null), Ct);
        await Commands().AddLineAsync(invoice.Id, null, new LineInput(Product.Id, "Special price", 1m, null, 99m, null), Ct);

        var line = invoice.Lines[0];
        Assert.Equal(Product.Id, line.ProductId);
        Assert.Equal("Consulting\nSenior level", line.Description);
        Assert.Equal(("HUR", 120m, 19m, 240m), (line.Unit, line.UnitPrice, line.TaxRate, line.NetAmount));
        Assert.Equal(("Special price", 99m), (invoice.Lines[1].Description, invoice.Lines[1].UnitPrice));
    }

    [Fact]
    public async Task ProductLines_RequireAnActiveProductInTheInvoiceCurrency()
    {
        var invoice = await DraftAsync();
        Task<Result<InvoiceLineId>> AddAsync(Guid productId, decimal? price = null) =>
            Commands().AddLineAsync(invoice.Id, null, new LineInput(productId, null, 1m, null, price, null), Ct);

        Assert.Equal(BillingErrors.ProductNotFound, (await AddAsync(Guid.NewGuid())).Error);
        _products[Product.Id] = Product with { Currency = "USD" };
        Assert.Equal(BillingErrors.ProductCurrencyMismatch, (await AddAsync(Product.Id)).Error);
        Assert.True((await AddAsync(Product.Id, price: 100m)).IsSuccess); // an explicit price is in the invoice currency
        _products[Product.Id] = Product with { IsActive = false };
        Assert.Equal(BillingErrors.ProductArchived, (await AddAsync(Product.Id)).Error);
    }

    [Fact]
    public async Task Issue_ReservesANumberForTheCurrentGermanYear_InsideOneTransaction()
    {
        var invoice = await DraftAsync();
        await Commands().AddLineAsync(invoice.Id, null, new LineInput(Product.Id, null, 1m, null, null, null), Ct);
        await Commands().UpdateDraftAsync(invoice.Id, 1, new DraftInput(Customer.Id, TestData.Today, null, 30, null), Ct);

        var result = await Commands().IssueAsync(invoice.Id, 5, Ct);

        Assert.True(result.IsSuccess);
        Assert.Equal("RE-0001", invoice.Number);
        Assert.Equal(_tenant, _numbers.Tenant);
        Assert.Equal(BillingCalendar.Today(TimeProvider.System).Year, _numbers.Year);
        Assert.True(_numbers.CalledInTransaction);
        Assert.Equal(1, _unitOfWork.Commits);
        Assert.Equal("Demo GmbH", invoice.Issuer.Name);
        Assert.Equal(5u, _repository.LastExpectedVersion);
    }

    [Fact]
    public async Task Issue_WithIncompleteCompanyDetails_ReservesNoNumber()
    {
        var invoice = await DraftAsync();
        await Commands().AddLineAsync(invoice.Id, null, new LineInput(Product.Id, null, 1m, null, null, null), Ct);
        await Commands().UpdateDraftAsync(invoice.Id, 1, new DraftInput(Customer.Id, TestData.Today, null, 14, null), Ct);
        _company = Company with { VatId = null, TaxNumber = null };

        var result = await Commands().IssueAsync(invoice.Id, 1, Ct);

        Assert.Equal(BillingErrors.CompanyIncomplete, result.Error);
        Assert.Equal(0, _numbers.Calls);
        Assert.Equal(0, _unitOfWork.Commits);
        Assert.Equal(InvoiceStatus.Draft, invoice.Status);
    }

    [Fact]
    public async Task Issue_RefreshesTheRecipient_AndRefusesArchivedCustomers()
    {
        var invoice = await DraftAsync();
        await Commands().AddLineAsync(invoice.Id, null, new LineInput(Product.Id, null, 1m, null, null, null), Ct);
        await Commands().UpdateDraftAsync(invoice.Id, 1, new DraftInput(Customer.Id, TestData.Today, null, 14, null), Ct);

        _customers[Customer.Id] = Customer with { IsActive = false };
        Assert.Equal(BillingErrors.CustomerArchived, (await Commands().IssueAsync(invoice.Id, 1, Ct)).Error);

        _customers[Customer.Id] = Customer with { Name = "Acme AG" };
        await Commands().IssueAsync(invoice.Id, 1, Ct);
        Assert.Equal("Acme AG", invoice.Recipient.Name);
    }

    [Fact]
    public async Task Cancel_AddsTheCancellationInvoice_WithTheNextNumber()
    {
        var invoice = TestData.Issued();
        _repository.Stored.Add(invoice);

        var result = await Commands().CancelAsync(invoice.Id, null, Ct);

        var cancellation = _repository.Stored.Single(i => i.Id == result.Value);
        Assert.Equal("RE-0001", cancellation.Number);
        Assert.Equal(InvoiceStatus.Cancelled, invoice.Status);
        Assert.Equal(1, _unitOfWork.Commits);
    }

    [Fact]
    public async Task Cancel_OfAPaidInvoice_ReservesNoNumber()
    {
        var invoice = TestData.Issued();
        invoice.RecordPayment(1m, TestData.Today, PaymentMethod.Cash, null, TestData.Today, TestData.Now);
        _repository.Stored.Add(invoice);

        var result = await Commands().CancelAsync(invoice.Id, null, Ct);

        Assert.Equal(BillingErrors.NotCancellable, result.Error);
        Assert.Equal(0, _numbers.Calls);
    }

    [Fact]
    public async Task DeleteDraft_RemovesOnlyDrafts()
    {
        var draft = await DraftAsync();
        var issued = TestData.Issued();
        _repository.Stored.Add(issued);

        Assert.True((await Commands().DeleteDraftAsync(draft.Id, null, Ct)).IsSuccess);
        Assert.Equal(BillingErrors.NotDraft, (await Commands().DeleteDraftAsync(issued.Id, null, Ct)).Error);
        Assert.Equal([issued], _repository.Stored);
    }

    [Theory]
    [InlineData(null, "2026-12-01", "Cash", "Billing.Payment.Amount.Invalid")]
    [InlineData("10", null, "Cash", "Billing.Payment.Date.Invalid")]
    [InlineData("10", "2026-12-01", "cash", "Billing.Payment.Method.Invalid")]
    [InlineData("10", "2026-12-01", "1", "Billing.Payment.Method.Invalid")]
    public async Task RecordPayment_ValidatesInput(string? amount, string? paidOn, string method, string code)
    {
        var input = new PaymentInput(
            amount is null ? null : decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture),
            paidOn is null ? null : DateOnly.Parse(paidOn, System.Globalization.CultureInfo.InvariantCulture),
            method,
            null);

        var result = await Commands().RecordPaymentAsync(InvoiceId.New(), null, input, Ct);

        Assert.Equal(code, result.Error!.Code);
    }

    private sealed class FakeRepository : IInvoiceRepository
    {
        public List<Invoice> Stored { get; } = [];

        public uint? LastExpectedVersion { get; private set; }

        public Task<Result<Invoice>> GetForUpdateAsync(InvoiceId id, uint? expectedVersion, CancellationToken cancellationToken)
        {
            LastExpectedVersion = expectedVersion;
            var invoice = Stored.Find(i => i.Id == id);
            return Task.FromResult<Result<Invoice>>(invoice is null ? BillingErrors.InvoiceNotFound : invoice);
        }

        public void Add(Invoice invoice) => Stored.Add(invoice);

        public void Remove(Invoice invoice) => Stored.Remove(invoice);
    }

    private sealed class FakeUnitOfWork : IBillingUnitOfWork
    {
        public bool InTransaction { get; private set; }

        public int Commits { get; private set; }

        public async Task<TResult> ExecuteInTransactionAsync<TResult>(Func<CancellationToken, Task<TResult>> work, CancellationToken cancellationToken)
            where TResult : Result
        {
            InTransaction = true;
            var result = await work(cancellationToken);
            InTransaction = false;
            if (result.IsSuccess)
            {
                Commits++;
            }

            return result;
        }

        public Task<Result> SaveChangesAsync(CancellationToken cancellationToken) => Task.FromResult(Result.Success());
    }

    private sealed class FakeNumbers : IInvoiceNumbers
    {
        public int Calls { get; private set; }

        public TenantId Tenant { get; private set; }

        public int Year { get; private set; }

        public bool CalledInTransaction { get; private set; }

        public FakeUnitOfWork? UnitOfWork { get; set; }

        public Task<string> NextAsync(TenantId tenantId, int year, CancellationToken cancellationToken)
        {
            Calls++;
            Tenant = tenantId;
            Year = year;
            CalledInTransaction = UnitOfWork?.InTransaction ?? true;
            return Task.FromResult($"RE-{Calls:D4}");
        }
    }

    private sealed class FakeCustomers(Dictionary<Guid, CustomerInfo> customers) : ICustomerDirectory
    {
        public Task<CustomerInfo?> FindAsync(Guid customerId, CancellationToken cancellationToken) =>
            Task.FromResult(customers.GetValueOrDefault(customerId));
    }

    private sealed class FakeProducts(Dictionary<Guid, ProductInfo> products) : IProductCatalog
    {
        public Task<ProductInfo?> FindAsync(Guid productId, CancellationToken cancellationToken) =>
            Task.FromResult(products.GetValueOrDefault(productId));
    }

    private sealed class FakeCompany(Func<CompanyInfo> company) : ICompanyDirectory
    {
        public Task<CompanyInfo> GetCurrentAsync(CancellationToken cancellationToken) => Task.FromResult(company());
    }

    private sealed class FakeUser(TenantId tenant) : ICurrentUser
    {
        public UserId? UserId => SharedKernel.Domain.UserId.New();

        public string? UserName => null;


        public TenantId? TenantId => tenant;
    }
}
