using Npgsql;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;
using static OpenIddict.Abstractions.OpenIddictExceptions;

namespace MagicLink.Samples.Hosted;

/// <summary>
/// Registers the applications that may sign people in through the MagicLink.NET this sample hosts. MagicLink.NET has no
/// API of its own for this: an app registers its clients with OpenIddict's <see cref="IOpenIddictApplicationManager"/>,
/// which keeps them in the PostgreSQL store. This runs at every start, so a changed client is updated in place.
/// </summary>
/// <param name="services">The app's services, for a scope with the application manager.</param>
/// <param name="webRedirectUri">Where MagicLink.NET sends the browser back with the authorization code: this app's own OpenID Connect callback.</param>
/// <param name="logger">Logs a lost race with another instance.</param>
internal sealed partial class SampleClientRegistration(IServiceProvider services, Uri webRedirectUri, ILogger<SampleClientRegistration> logger) : IHostedService
{
    /// <summary>The client id of this app's own pages.</summary>
    public const string WebClientId = "hosted-sample";

    /// <summary>The client id a command-line tool uses for the device flow, such as samples/MagicLink.NET.Samples.DeviceFlow.</summary>
    public const string CliClientId = "hosted-sample-cli";

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        foreach (var client in Clients())
        {
            // Several instances of an app may start at the same time. The one that loses the race gets a
            // ConcurrencyException on the update or a unique violation on the insert; it reads the client again and finds
            // it registered, so a retry is enough. The container image takes a PostgreSQL advisory lock instead.
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    await RegisterAsync(client, cancellationToken).ConfigureAwait(false);
                    break;
                }
                catch (Exception exception) when (attempt < 3 && IsLostRace(exception))
                {
                    LogLostRace(logger, client.ClientId, attempt);
                }
            }
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private static bool IsLostRace(Exception exception) =>
        exception is ConcurrencyException or PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };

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

    [LoggerMessage(Level = LogLevel.Information, Message = "Another instance registered client {ClientId} at the same time; trying again, attempt {Attempt}.")]
    private static partial void LogLostRace(ILogger logger, string? clientId, int attempt);
}
