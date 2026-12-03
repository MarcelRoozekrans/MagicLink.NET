// docs/hosting.md: registering an application. A type of the app's own, so it shows its using directives.
#region Hosting_ClientRegistration
using Npgsql;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

public sealed class ClientRegistration(IServiceProvider services, string storeConnectionString) : IHostedService
{
    // The advisory lock's key: any 64-bit number of your own that no other code locks on in this database. This one
    // spells "MYAPPCL1" in ASCII. MagicLink.NET's store takes a lock of its own for its migrations, under another key.
    private const long RegistrationLock = 0x4D59_4150_5043_4C31L;

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var client = new OpenIddictApplicationDescriptor
        {
            ClientId = "wiki",
            ClientType = ClientTypes.Public,
            RedirectUris = { new Uri("https://wiki.example.com/signin-oidc") },
            Permissions =
            {
                Permissions.Endpoints.Authorization,
                Permissions.Endpoints.Token,
                Permissions.GrantTypes.AuthorizationCode,
                Permissions.ResponseTypes.Code,
                Permissions.Scopes.Email,
            },
            Requirements = { Requirements.Features.ProofKeyForCodeExchange },
        };

        // Several instances may start together. Two that both find no client would both try to add it, and the second
        // fails: OpenIddict refuses a duplicate client id before it writes. A PostgreSQL advisory lock lets one instance
        // look up and write at a time. The lock belongs to this connection's session, so the connection stays open until
        // the lock is released. Release it explicitly: with connection pooling, closing the connection does not end its
        // session right away.
        await using var connection = new NpgsqlConnection(storeConnectionString);
        await connection.OpenAsync(cancellationToken);
        await ExecuteAsync(connection, "SELECT pg_advisory_lock(@key)", cancellationToken);
        try
        {
            await RegisterAsync(client, cancellationToken);
        }
        finally
        {
            await ExecuteAsync(connection, "SELECT pg_advisory_unlock(@key)", CancellationToken.None);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("key", RegistrationLock);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private async Task RegisterAsync(OpenIddictApplicationDescriptor client, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();

        var existing = await manager.FindByClientIdAsync(client.ClientId!, cancellationToken);
        if (existing is null)
        {
            await manager.CreateAsync(client, cancellationToken);
        }
        else
        {
            await manager.UpdateAsync(existing, client, cancellationToken);
        }
    }
}
#endregion
