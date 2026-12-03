using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace MagicLink.PostgreSql.Tests;

/// <summary>
/// PersistKeysToMagicLinkStore: the key ring of Data Protection in the store, shared by every host on the database
/// (spec "deliver as a NuGet package and a container image", criterion 4, issue #75). Own database.
/// </summary>
public sealed class DataProtectionKeyStoreTests(StoreFixture fixture) : IClassFixture<StoreFixture>
{
    private const string ApplicationName = "MagicLink.NET.PostgreSql.Tests";

    private ServiceProvider BuildServices()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddOpenIddict().AddCore(options => options.UsePostgreSql(store =>
        {
            store.ConnectionString = fixture.Database.ConnectionString;
            store.PruneExpiredData = false;
        }));
        services.AddDataProtection().SetApplicationName(ApplicationName).PersistKeysToMagicLinkStore();
        return services.BuildServiceProvider();
    }

    [Fact]
    public void The_extension_points_the_key_manager_at_the_store()
    {
        using var services = BuildServices();

        var options = services.GetRequiredService<IOptions<KeyManagementOptions>>().Value;

        Assert.IsType<DataProtectionKeyRepository>(options.XmlRepository);
    }

    [Fact]
    public async Task What_one_host_protects_another_host_on_the_same_database_unprotects()
    {
        using var first = BuildServices();
        using var second = BuildServices();

        var protectedText = first.GetDataProtector("issue-75").Protect("a session");
        var text = second.GetDataProtector("issue-75").Unprotect(protectedText);

        Assert.Equal("a session", text);
        Assert.Equal(1, await fixture.Database.ScalarAsync<long>("SELECT count(*) FROM magiclink.data_protection_keys"));
        Assert.StartsWith("<key ", await fixture.Database.ScalarAsync<string>("SELECT xml FROM magiclink.data_protection_keys"), StringComparison.Ordinal);
    }
}
