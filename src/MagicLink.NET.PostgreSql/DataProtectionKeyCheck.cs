using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Hosting;
using Npgsql;

namespace MagicLink.PostgreSql;

/// <summary>
/// Reads the key ring's table once while the host starts, after the store's migrations have run in
/// <see cref="IHostedLifecycleService.StartingAsync"/> and before the web server starts. Without the table, every page
/// that needs Data Protection would fail; this fails the start instead, with a message that says how to create it.
/// </summary>
internal sealed class DataProtectionKeyCheck(IServiceProvider services) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var database = MagicLinkDataProtectionBuilderExtensions.StoreOf(services);
        var connection = await database.DataSource.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using (connection.ConfigureAwait(false))
        {
            using var command = new NpgsqlCommand("SELECT 1 FROM magiclink.data_protection_keys LIMIT 1", connection);
            try
            {
                await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (PostgresException exception) when (exception.SqlState is PostgresErrorCodes.UndefinedTable or PostgresErrorCodes.InvalidSchemaName)
            {
                throw new InvalidOperationException(
                    $"The Data Protection key ring is kept in the MagicLink.NET store, but table {DataProtectionKeyRepository.Table} does not exist. " +
                    "Apply the store's migrations: leave MagicLinkPostgreSqlOptions.ApplyMigrationsOnStartup on, which is " +
                    "MagicLink__Store__ApplyMigrationsOnStartup in the container image, or have a DBA apply the scripts the " +
                    "MagicLink.NET.PostgreSql package ships under sql/, including 002_create_data_protection_keys.sql.",
                    exception);
            }
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
