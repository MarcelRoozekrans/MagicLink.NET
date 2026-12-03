using System.Xml.Linq;

namespace MagicLink.PostgreSql.Tests;

/// <summary>The Data Protection key ring in the store's table, read and written as the framework does. Own database.</summary>
public sealed class DataProtectionKeyRepositoryTests(StoreFixture fixture) : IClassFixture<StoreFixture>
{
    [Fact]
    public async Task Stored_elements_come_back_in_the_order_they_were_stored_with_their_friendly_name()
    {
        var repository = new DataProtectionKeyRepository(fixture.Store);
        var first = new XElement("key", new XAttribute("id", "first"), new XElement("descriptor", "one"));
        var second = new XElement("key", new XAttribute("id", "second"), new XElement("descriptor", "two"));

        repository.StoreElement(first, "key-first");
        repository.StoreElement(second, "key-second");

        var elements = repository.GetAllElements();
        Assert.Equal(["first", "second"], elements.Select(static element => (string)element.Attribute("id")!), StringComparer.Ordinal);
        Assert.True(XNode.DeepEquals(first, elements.First()));
        Assert.True(XNode.DeepEquals(second, elements.Last()));
        Assert.Equal("key-first", await fixture.Database.ScalarAsync<string>(
            "SELECT friendly_name FROM magiclink.data_protection_keys ORDER BY id LIMIT 1"));
        Assert.Equal(2, await fixture.Database.ScalarAsync<long>(
            "SELECT count(*) FROM magiclink.data_protection_keys WHERE created_at > now() - interval '1 minute'"));
    }
}
