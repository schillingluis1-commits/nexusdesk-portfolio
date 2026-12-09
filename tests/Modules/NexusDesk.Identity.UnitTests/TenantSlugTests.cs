using NexusDesk.Identity.Core.Domain;

namespace NexusDesk.Identity.UnitTests;

public class TenantSlugTests
{
    [Theory]
    [InlineData("Acme GmbH", "acme-gmbh")]
    [InlineData("Müller & Söhne GmbH", "mueller-soehne-gmbh")]
    [InlineData("Straßenbau Groß KG", "strassenbau-gross-kg")]
    [InlineData("Café Élan", "cafe-elan")]
    [InlineData("  --Hello,   World!--  ", "hello-world")]
    [InlineData("A1 Services 24/7", "a1-services-24-7")]
    [InlineData("株式会社", "org")]
    [InlineData("!!!", "org")]
    public void FromName_BuildsUrlSafeSlugs(string name, string expected)
    {
        Assert.Equal(expected, TenantSlug.FromName(name));
    }

    [Fact]
    public void FromName_TruncatesLongNamesWithoutTrailingDash()
    {
        var slug = TenantSlug.FromName(new string('a', 59) + " bbbbbb");

        Assert.True(slug.Length <= TenantSlug.MaxLength);
        Assert.False(slug.EndsWith('-'));
    }

    [Fact]
    public void WithSuffix_StaysWithinMaxLengthAndDiffers()
    {
        var slug = new string('a', TenantSlug.MaxLength);

        var first = TenantSlug.WithSuffix(slug);
        var second = TenantSlug.WithSuffix(slug);

        Assert.True(first.Length <= TenantSlug.MaxLength);
        Assert.NotEqual(first, second);
        Assert.Matches("^a+-[0-9a-f]{6}$", first);
    }
}
