using NexusDesk.Catalog.Core.Application;
using NexusDesk.Catalog.Core.Domain;
using NexusDesk.SharedKernel.Application;
using NexusDesk.SharedKernel.Domain;
using NexusDesk.SharedKernel.Results;

namespace NexusDesk.Catalog.UnitTests;

public class ProductCommandsTests
{
    private static readonly ProductInput ValidInput = new("cons-1", "Consulting", null, "HUR", 120m, "EUR", 19m);

    private readonly FakeRepository _repository = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly TenantId _tenant = TenantId.New();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ProductCommands Commands() => new(_repository, _unitOfWork, new FakeUser(_tenant), TimeProvider.System);

    [Fact]
    public async Task Create_AssignsTheTenant_AndSaves()
    {
        var result = await Commands().CreateAsync(ValidInput, Ct);

        var product = Assert.Single(_repository.Added);
        Assert.Equal(result.Value, product.Id);
        Assert.Equal(_tenant, product.TenantId);
        Assert.Equal("CONS-1", product.Sku);
        Assert.Equal(1, _unitOfWork.Saves);
    }

    [Fact]
    public async Task Create_WithInvalidInput_TouchesNothing()
    {
        var result = await Commands().CreateAsync(ValidInput with { UnitPrice = -1m }, Ct);

        Assert.Equal(CatalogErrors.UnitPriceInvalid, result.Error);
        Assert.Empty(_repository.Added);
        Assert.Equal(0, _unitOfWork.Saves);
    }

    [Fact]
    public async Task Create_WithATakenSku_ReportsIt()
    {
        _unitOfWork.Outcome = CatalogErrors.SkuTaken;

        var result = await Commands().CreateAsync(ValidInput, Ct);

        Assert.Equal(CatalogErrors.SkuTaken, result.Error);
    }

    [Fact]
    public async Task Update_PassesTheExpectedVersionToTheRepository()
    {
        var product = Product.Create(_tenant, TestData.Details(), TestData.Now);
        _repository.Stored = product;

        var result = await Commands().UpdateAsync(product.Id, 7, ValidInput with { Name = "Workshop" }, Ct);

        Assert.True(result.IsSuccess);
        Assert.Equal(7u, _repository.LastExpectedVersion);
        Assert.Equal("Workshop", product.Name);
        Assert.Equal(1, _unitOfWork.Saves);
    }

    [Fact]
    public async Task Update_WithInvalidInput_DoesNotLoad()
    {
        var result = await Commands().UpdateAsync(ProductId.New(), 1, ValidInput with { Unit = "XYZ" }, Ct);

        Assert.Equal(CatalogErrors.UnitInvalid, result.Error);
        Assert.Equal(0, _repository.Loads);
    }

    [Fact]
    public async Task Update_OfUnknownProduct_IsNotFound()
    {
        var result = await Commands().UpdateAsync(ProductId.New(), 1, ValidInput, Ct);

        Assert.Equal(CatalogErrors.ProductNotFound, result.Error);
        Assert.Equal(0, _unitOfWork.Saves);
    }

    [Fact]
    public async Task UpdatingAnArchivedProduct_IsRefused_AndNotSaved()
    {
        var product = Product.Create(_tenant, TestData.Details(), TestData.Now);
        product.Archive(TestData.Now);
        _repository.Stored = product;

        var result = await Commands().UpdateAsync(product.Id, 1, ValidInput, Ct);

        Assert.Equal(CatalogErrors.ProductArchived, result.Error);
        Assert.Equal(0, _unitOfWork.Saves);
    }

    [Fact]
    public async Task ArchiveAndReactivate_Save()
    {
        var product = Product.Create(_tenant, TestData.Details(), TestData.Now);
        _repository.Stored = product;

        await Commands().ArchiveAsync(product.Id, null, Ct);
        Assert.Equal(ProductStatus.Archived, product.Status);
        await Commands().ReactivateAsync(product.Id, null, Ct);
        Assert.Equal(ProductStatus.Active, product.Status);

        Assert.Equal(2, _unitOfWork.Saves);
        Assert.Null(_repository.LastExpectedVersion);
    }

    private sealed class FakeRepository : IProductRepository
    {
        public List<Product> Added { get; } = [];

        public Product? Stored { get; set; }

        public uint? LastExpectedVersion { get; private set; }

        public int Loads { get; private set; }

        public Task<Result<Product>> GetForUpdateAsync(ProductId id, uint? expectedVersion, CancellationToken cancellationToken)
        {
            Loads++;
            LastExpectedVersion = expectedVersion;
            return Task.FromResult<Result<Product>>(Stored is not null && Stored.Id == id ? Stored : CatalogErrors.ProductNotFound);
        }

        public void Add(Product product) => Added.Add(product);
    }

    private sealed class FakeUnitOfWork : ICatalogUnitOfWork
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
