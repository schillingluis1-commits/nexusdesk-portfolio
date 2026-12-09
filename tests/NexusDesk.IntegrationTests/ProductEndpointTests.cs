using System.Net;
using System.Net.Http.Json;
using NexusDesk.IntegrationTests.Infrastructure;

namespace NexusDesk.IntegrationTests;

/// <summary>The Catalog API end to end: HTTP → handlers → EF Core → PostgreSQL, including SKU uniqueness and money precision.</summary>
public sealed class ProductEndpointTests(PostgresFixture postgres) : IAsyncDisposable
{
    private readonly NexusDeskApiFactory _factory = new(postgres.ConnectionString);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    private async Task<ApiClient> SignedInAsync()
    {
        var client = await ApiClient.CreateAsync(_factory, Ct);
        await client.RegisterAsync("Catalog Test GmbH", Ct);
        return client;
    }

    private static string Url(Guid id, string suffix = "") => $"/api/v1/products/{id}{suffix}";

    private static object Body(string sku = "SKU-1", string name = "Widget", decimal unitPrice = 10m, decimal taxRate = 19m) =>
        new { sku, name, unit = "H87", unitPrice, currency = "EUR", taxRate };

    [Fact]
    public async Task Create_NormalizesInput_AndReturnsLocationAndETag()
    {
        using var client = await SignedInAsync();

        using var response = await client.PostAsync("/api/v1/products", new
        {
            sku = " cons-senior ",
            name = "  Senior consulting ",
            description = "Per started hour.",
            unit = "HUR",
            unitPrice = 149.5m,
            currency = "eur",
            taxRate = 19m,
        }, Ct);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var product = (await response.Content.ReadFromJsonAsync<ProductDto>(Ct))!;
        Assert.Equal($"/api/v1/products/{product.Id}", response.Headers.Location!.OriginalString);
        Assert.Equal(product.ETag, response.Headers.ETag!.ToString());
        Assert.Equal("CONS-SENIOR", product.Sku);
        Assert.Equal("Senior consulting", product.Name);
        Assert.Equal("Per started hour.", product.Description);
        Assert.Equal("HUR", product.Unit);
        Assert.Equal(149.5m, product.UnitPrice);
        Assert.Equal("EUR", product.Currency);
        Assert.Equal(19m, product.TaxRate);
        Assert.Equal("Active", product.Status);
    }

    [Fact]
    public async Task Prices_KeepAllFourDecimalPlacesExactly()
    {
        using var client = await SignedInAsync();

        var product = await client.CreateProductAsync("KWH-1", "Electricity", Ct, unitPrice: 0.3127m, unit: "KWH");

        var stored = await client.Http.GetFromJsonAsync<ProductDto>(Url(product.Id), Ct);
        Assert.Equal(0.3127m, stored!.UnitPrice);
        Assert.Equal(0.3127m, await postgres.ScalarAsync<decimal>(
            "SELECT unit_price FROM catalog.products WHERE id = @id", ("id", product.Id)));
    }

    [Theory]
    [InlineData("""{"sku":"A","name":"B","unit":"H87","unitPrice":-1,"currency":"EUR","taxRate":19}""", "Catalog.Product.UnitPrice.Invalid")]
    [InlineData("""{"sku":"A","name":"B","unit":"H87","unitPrice":1.00001,"currency":"EUR","taxRate":19}""", "Catalog.Product.UnitPrice.Invalid")]
    [InlineData("""{"sku":"A","name":"B","unit":"H87","currency":"EUR","taxRate":19}""", "Catalog.Product.UnitPrice.Required")]
    [InlineData("""{"sku":"A","name":"B","unit":"piece","unitPrice":1,"currency":"EUR","taxRate":19}""", "Catalog.Product.Unit.Invalid")]
    [InlineData("""{"sku":"A B","name":"B","unit":"H87","unitPrice":1,"currency":"EUR","taxRate":19}""", "Catalog.Product.Sku.Invalid")]
    [InlineData("""{"sku":"A","name":"B","unit":"H87","unitPrice":1,"currency":"EUR","taxRate":101}""", "Catalog.Product.TaxRate.Invalid")]
    public async Task Create_WithInvalidInput_ReturnsProblemWithCode(string json, string code)
    {
        using var client = await SignedInAsync();

        using var response = await client.Http.PostAsync("/api/v1/products", new StringContent(json, System.Text.Encoding.UTF8, "application/json"), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(code, (await response.Content.ReadFromJsonAsync<ProblemDto>(Ct))!.Code);
    }

    [Fact]
    public async Task Create_WithATakenSku_Returns409_CaseInsensitive()
    {
        using var client = await SignedInAsync();
        await client.CreateProductAsync("WIDGET-1", "Widget", Ct);

        using var response = await client.PostAsync("/api/v1/products", Body(sku: "widget-1", name: "Another widget"), Ct);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("Catalog.Product.Sku.Taken", (await response.Content.ReadFromJsonAsync<ProblemDto>(Ct))!.Code);
    }

    [Fact]
    public async Task ConcurrentCreates_WithTheSameSku_OnlyOneWins()
    {
        using var client = await SignedInAsync();

        var responses = await Task.WhenAll(Enumerable.Range(1, 5)
            .Select(i => client.PostAsync("/api/v1/products", Body(sku: "RACE", name: $"Racer {i}"), Ct)));

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(4, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        foreach (var response in responses)
        {
            response.Dispose();
        }
    }

    [Fact]
    public async Task Update_ToAnotherProductsSku_Returns409()
    {
        using var client = await SignedInAsync();
        await client.CreateProductAsync("FIRST", "First", Ct);
        var second = await client.CreateProductAsync("SECOND", "Second", Ct);

        using var response = await client.SendAsync(HttpMethod.Put, Url(second.Id), Body(sku: "first", name: "Second"), second.ETag, Ct);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("Catalog.Product.Sku.Taken", (await response.Content.ReadFromJsonAsync<ProblemDto>(Ct))!.Code);
    }

    [Fact]
    public async Task Get_ReturnsTheProductWithItsETag()
    {
        using var client = await SignedInAsync();
        var created = await client.CreateProductAsync("SKU-1", "Widget", Ct);

        using var response = await client.Http.GetAsync(Url(created.Id), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(created.ETag, response.Headers.ETag!.ToString());
        Assert.Equivalent(created, await response.Content.ReadFromJsonAsync<ProductDto>(Ct), strict: true);
    }

    [Fact]
    public async Task Get_UnknownProduct_Returns404()
    {
        using var client = await SignedInAsync();

        using var response = await client.Http.GetAsync(Url(Guid.NewGuid()), Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Update_WithoutIfMatch_Returns428()
    {
        using var client = await SignedInAsync();
        var product = await client.CreateProductAsync("SKU-1", "Widget", Ct);

        using var response = await client.SendAsync(HttpMethod.Put, Url(product.Id), Body(), null, Ct);

        Assert.Equal(HttpStatusCode.PreconditionRequired, response.StatusCode);
    }

    [Fact]
    public async Task Update_WithCurrentVersion_SavesAndReturnsANewVersion()
    {
        using var client = await SignedInAsync();
        var product = await client.CreateProductAsync("SKU-1", "Widget", Ct);

        using var response = await client.SendAsync(
            HttpMethod.Put, Url(product.Id), Body(name: "Widget Pro", unitPrice: 12.5m, taxRate: 7m), product.ETag, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = (await response.Content.ReadFromJsonAsync<ProductDto>(Ct))!;
        Assert.Equal("Widget Pro", updated.Name);
        Assert.Equal(12.5m, updated.UnitPrice);
        Assert.Equal(7m, updated.TaxRate);
        Assert.NotEqual(product.Version, updated.Version);
        Assert.Equal(updated.ETag, response.Headers.ETag!.ToString());
    }

    [Fact]
    public async Task LostUpdates_ArePrevented()
    {
        using var client = await SignedInAsync();
        var product = await client.CreateProductAsync("SKU-1", "Widget", Ct);

        // Two people opened the same version; the first one saves.
        using var first = await client.SendAsync(HttpMethod.Put, Url(product.Id), Body(unitPrice: 11m), product.ETag, Ct);
        using var second = await client.SendAsync(HttpMethod.Put, Url(product.Id), Body(unitPrice: 99m), product.ETag, Ct);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.PreconditionFailed, second.StatusCode);
        Assert.Equal("Catalog.Product.Modified", (await second.Content.ReadFromJsonAsync<ProblemDto>(Ct))!.Code);
        var stored = await client.Http.GetFromJsonAsync<ProductDto>(Url(product.Id), Ct);
        Assert.Equal(11m, stored!.UnitPrice);
    }

    [Fact]
    public async Task ArchivedProducts_AreHiddenByDefault_AndReadOnly()
    {
        using var client = await SignedInAsync();
        var active = await client.CreateProductAsync("ACTIVE", "Active One", Ct);
        var archived = await client.CreateProductAsync("ARCHIVED", "Archived One", Ct);

        using var archive = await client.PostAsync(Url(archived.Id, "/archive"), null, Ct);
        var afterArchive = (await archive.Content.ReadFromJsonAsync<ProductDto>(Ct))!;
        using var edit = await client.SendAsync(HttpMethod.Put, Url(archived.Id), Body(sku: "ARCHIVED"), afterArchive.ETag, Ct);
        var defaultList = await client.Http.GetFromJsonAsync<ProductPageDto>("/api/v1/products", Ct);
        var archivedList = await client.Http.GetFromJsonAsync<ProductPageDto>("/api/v1/products?status=archived", Ct);
        var allList = await client.Http.GetFromJsonAsync<ProductPageDto>("/api/v1/products?status=all", Ct);

        Assert.Equal(HttpStatusCode.OK, archive.StatusCode);
        Assert.Equal("Archived", afterArchive.Status);
        Assert.Equal(HttpStatusCode.Conflict, edit.StatusCode);
        Assert.Equal("Catalog.Product.Archived", (await edit.Content.ReadFromJsonAsync<ProblemDto>(Ct))!.Code);
        Assert.Equal([active.Id], defaultList!.Items.Select(p => p.Id));
        Assert.Equal([archived.Id], archivedList!.Items.Select(p => p.Id));
        Assert.Equal(2, allList!.Items.Count);

        using var reactivate = await client.PostAsync(Url(archived.Id, "/reactivate"), null, Ct);
        Assert.Equal("Active", (await reactivate.Content.ReadFromJsonAsync<ProductDto>(Ct))!.Status);
    }

    [Fact]
    public async Task List_PagesThroughAllProductsInNameOrder()
    {
        using var client = await SignedInAsync();
        string[] names = ["delta", "Alpha", "charlie", "Echo", "bravo", "Alpha", "foxtrot"];
        for (var i = 0; i < names.Length; i++)
        {
            await client.CreateProductAsync($"P-{i}", names[i], Ct);
        }

        var seen = new List<ProductSummaryDto>();
        string? cursor = null;
        var pages = 0;
        do
        {
            var url = "/api/v1/products?limit=3" + (cursor is null ? "" : $"&cursor={cursor}");
            var page = (await client.Http.GetFromJsonAsync<ProductPageDto>(url, Ct))!;
            seen.AddRange(page.Items);
            cursor = page.NextCursor;
            pages++;
        }
        while (cursor is not null);

        Assert.Equal(3, pages);
        Assert.Equal(7, seen.Select(p => p.Id).Distinct().Count());
        Assert.Equal(["Alpha", "Alpha", "bravo", "charlie", "delta", "Echo", "foxtrot"], seen.Select(p => p.Name));
        Assert.Equal(["P-1", "P-5"], seen.Take(2).Select(p => p.Sku)); // equal names: SKU decides
    }

    [Fact]
    public async Task Search_MatchesSkuAndName_CaseInsensitive()
    {
        using var client = await SignedInAsync();
        var widget = await client.CreateProductAsync("WID-100", "Blue widget", Ct);
        var underscore = await client.CreateProductAsync("A_B", "Gadget", Ct);
        await client.CreateProductAsync("AXB", "Other", Ct);

        async Task<IEnumerable<Guid>> SearchAsync(string term) =>
            (await client.Http.GetFromJsonAsync<ProductPageDto>($"/api/v1/products?search={Uri.EscapeDataString(term)}", Ct))!.Items.Select(p => p.Id);

        Assert.Equal([widget.Id], await SearchAsync("BLUE"));
        Assert.Equal([widget.Id], await SearchAsync("wid-1"));
        Assert.Equal([underscore.Id], await SearchAsync("a_b")); // "_" is matched literally, not as a wildcard
    }

    [Theory]
    [InlineData("?status=deleted")]
    [InlineData("?cursor=not-a-cursor")]
    public async Task List_RejectsInvalidParameters(string query)
    {
        using var client = await SignedInAsync();

        using var response = await client.Http.GetAsync("/api/v1/products" + query, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Products_RequireASession()
    {
        using var anonymous = await ApiClient.CreateAsync(_factory, Ct);

        using var response = await anonymous.Http.GetAsync("/api/v1/products", Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
