using NexusDesk.Catalog.Core.Domain;
using NexusDesk.SharedKernel.Domain;

namespace NexusDesk.Catalog.UnitTests;

internal static class TestData
{
    public static readonly DateTimeOffset Now = new(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);

    public static ProductDetails Details(string sku = "CONS-1", string name = "Consulting", decimal price = 120m) =>
        ProductDetails.Create(sku, name, null, "HUR", price, "EUR", 19m).Value;

    public static Product NewProduct() => Product.Create(TenantId.New(), Details(), Now);
}
