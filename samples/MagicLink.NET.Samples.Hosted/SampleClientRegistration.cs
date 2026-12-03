using Npgsql;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace MagicLink.Samples.Hosted;

/// <summary>
/// Registers the applications that may sign people in through the MagicLink.NET this sample hosts. MagicLink.NET has no
/// API of its own for this: an app registers its clients with OpenIddict's <see cref="IOpenIddictApplicationManager"/>,
/// which keeps them in the PostgreSQL store. This runs at every start, so a changed client is updated in place.
/// </summary>
/// <remarks>
/// The web client has one redirect URI, this instance's own callback, so the sample runs one origin per database: an
/// instance on another address that shares the database replaces the redirect URI at its start, and the first instance
/// can no longer sign in. Several instances behind one address, as in a real deployment, are fine.
/// </remarks>
/// <param name="services">The app's services, for a scope with the application manager.</param>
/// <param name="storeConnectionString">The store's PostgreSQL database, where the registration takes its lock.</param>
/// <param name="webRedirectUri">Where MagicLink.NET sends the browser back with the authorization code: this app's own OpenID Connect callback.</param>
/// <param name="logger">Logs the registration.</param>
internal sealed partial class SampleClientRegistration(
    IServiceProvider services, string storeConnectionString, Uri webRedirectUri, ILogger<SampleClientRegistration> logger) : IHostedService
{
    /// <summary>The client id of this app's own pages.</summary>
    public const string WebClientId = "hosted-sample";

    /// <summary>The client id a command-line tool uses for the device flow, such as samples/MagicLink.NET.Samples.DeviceFlow.</summary>
    public const string CliClientId = "hosted-sample-cli";

    // "MLSAMPL1": the sample's own advisory lock key, apart from the store's migration lock.
    private const long LockKey = 0x4D4C_5341_4D50_4C31L;

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        // Several instances of an app may start at the same time. Each looks a client up and then adds or updates it, and
        // OpenIddict checks for a duplicate client id before it writes, so two instances that both find no client would
        // both try to add it. A PostgreSQL advisory lock around the lookup and the write lets one instance register at a
        // time; the next one finds the clients and updates them. The container image does the same.
        var connection = new NpgsqlConnection(storeConnectionString);
        await using (connection.ConfigureAwait(false))
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            await ExecuteAsync(connection, "SELECT pg_advisory_lock(@key)", cancellationToken).ConfigureAwait(false);
            try
            {
                foreach (var client in Clients())
                {
                    await RegisterAsync(client, cancellationToken).ConfigureAwait(false);
                }
            }
            finally
            {
                await ExecuteAsync(connection, "SELECT pg_advisory_unlock(@key)", CancellationToken.None).ConfigureAwait(false);
            }
        }

        LogRegistered(logger, WebClientId, CliClientId, webRedirectUri);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, CancellationToken cancellationToken)
    {
        var command = new NpgsqlCommand(sql, connection);
        await using (command.ConfigureAwait(false))
        {
            command.Parameters.AddWithValue("key", LockKey);
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task RegisterAsync(OpenIddictApplicationDescriptor client, CancellationToken cancellationToken)
    {
        var scope = services.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
            var existing = await manager.FindByClientIdAsync(client.ClientId!, cancellationToken).ConfigureAwait(false);
            if (existing is null)
            {
                await manager.CreateAsync(client, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                // Replaces the stored client, its redirect URIs included; see the remarks on this class.
                await manager.UpdateAsync(existing, client, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private IEnumerable<OpenIddictApplicationDescriptor> Clients()
    {
        // This app's pages: a public client with the authorization code flow and PKCE. A web app with a server side may
        // also be confidential, with ClientType Confidential and a ClientSecret it keeps as a secret.
        yield return new OpenIddictApplicationDescriptor
        {
            ClientId = WebClientId,
            DisplayName = "MagicLink.NET hosted sample",
            ClientType = ClientTypes.Public,
            RedirectUris = { webRedirectUri },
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

        // A command-line tool: the device flow, where the person types a user code in a browser. It has no redirect URI.
        yield return new OpenIddictApplicationDescriptor
        {
            ClientId = CliClientId,
            DisplayName = "MagicLink.NET device flow sample",
            ClientType = ClientTypes.Public,
            Permissions =
            {
                Permissions.Endpoints.DeviceAuthorization,
                Permissions.Endpoints.Token,
                Permissions.GrantTypes.DeviceCode,
                Permissions.Scopes.Email,
            },
        };
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Registered clients {WebClientId}, with redirect URI {RedirectUri}, and {CliClientId}.")]
    private static partial void LogRegistered(ILogger logger, string webClientId, string cliClientId, Uri redirectUri);
}
