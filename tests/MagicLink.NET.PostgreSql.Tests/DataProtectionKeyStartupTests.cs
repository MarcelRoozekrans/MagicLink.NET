using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace MagicLink.PostgreSql.Tests;

/// <summary>PersistKeysToMagicLinkStore without the store or without its table. Own database, left without migrations.</summary>
public sealed class DataProtectionKeyStartupTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Migrations_off_and_no_table_fails_the_start_and_names_the_setting()
    {
        var builder = Host.CreateEmptyApplicationBuilder(settings: null);
        builder.Services.AddOpenIddict().AddCore(options => options.UsePostgreSql(store =>
        {
            store.ConnectionString = database.ConnectionString;
            store.ApplyMigrationsOnStartup = false;
            store.PruneExpiredData = false;
        }));
        builder.Services.AddDataProtection().PersistKeysToMagicLinkStore();
        using var host = builder.Build();

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => host.StartAsync(Cancel));

        Assert.Contains("magiclink.data_protection_keys", error.Message, StringComparison.Ordinal);
        Assert.Contains("ApplyMigrationsOnStartup", error.Message, StringComparison.Ordinal);
        Assert.Contains("MagicLink__Store__ApplyMigrationsOnStartup", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Without_the_store_the_key_manager_says_UsePostgreSql_is_missing()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDataProtection().PersistKeysToMagicLinkStore();
        using var provider = services.BuildServiceProvider();

        var error = Assert.Throws<InvalidOperationException>(() => provider.GetRequiredService<IOptions<KeyManagementOptions>>().Value);

        Assert.Contains("UsePostgreSql", error.Message, StringComparison.Ordinal);
    }
}
