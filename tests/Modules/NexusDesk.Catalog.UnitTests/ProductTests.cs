using NexusDesk.Catalog.Core.Domain;
using NexusDesk.SharedKernel.Domain;

namespace NexusDesk.Catalog.UnitTests;

public class ProductTests
{
    private static readonly DateTimeOffset Later = TestData.Now.AddHours(1);

    [Fact]
    public void Create_StartsActive_WithTheGivenData()
    {
        var tenant = TenantId.New();

        var product = Product.Create(tenant, TestData.Details(), TestData.Now);

        Assert.Equal(tenant, product.TenantId);
        Assert.Equal(ProductStatus.Active, product.Status);
        Assert.Equal("CONS-1", product.Sku);
        Assert.Equal("HUR", product.Unit);
        Assert.Equal(Money.Of(120m, "EUR"), product.UnitPrice);
        Assert.Equal(19m, product.TaxRate);
        Assert.Equal(TestData.Now, product.CreatedAt);
        Assert.Equal(TestData.Now, product.UpdatedAt);
    }

    [Fact]
    public void Update_ReplacesTheData_AndRecordsTheTime()
    {
        var product = TestData.NewProduct();

        var result = product.Update(TestData.Details("CONS-2", "Senior consulting", 150m), Later);

        Assert.True(result.IsSuccess);
        Assert.Equal("CONS-2", product.Sku);
        Assert.Equal("Senior consulting", product.Name);
        Assert.Equal(150m, product.UnitPrice.Amount);
        Assert.Equal(Later, product.UpdatedAt);
    }

    [Fact]
    public void ArchivedProducts_CantBeChanged_UntilReactivated()
    {
        var product = TestData.NewProduct();
        product.Archive(Later);

        var refused = product.Update(TestData.Details(name: "Changed"), Later);
        product.Reactivate(Later);
        var accepted = product.Update(TestData.Details(name: "Changed"), Later);

        Assert.Equal(CatalogErrors.ProductArchived, refused.Error);
        Assert.True(accepted.IsSuccess);
        Assert.Equal("Changed", product.Name);
    }

    [Fact]
    public void ArchiveAndReactivate_AreIdempotent()
    {
        var product = TestData.NewProduct();

        product.Archive(Later);
        product.Archive(Later.AddHours(1));
        Assert.Equal(ProductStatus.Archived, product.Status);
        Assert.Equal(Later, product.UpdatedAt); // the second archive changed nothing

        product.Reactivate(Later.AddHours(2));
        product.Reactivate(Later.AddHours(3));
        Assert.Equal(ProductStatus.Active, product.Status);
        Assert.Equal(Later.AddHours(2), product.UpdatedAt);
    }
}
