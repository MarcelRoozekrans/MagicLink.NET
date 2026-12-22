using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace MagicLink.AotProof;

/// <summary>
/// Registers the proof's fixed client when the app starts. When it already exists, it is updated to match, so a restart
/// on the same PostgreSQL database works and gets the client's current permissions. Proof-only.
/// </summary>
internal sealed class ProofClientRegistration(IServiceProvider services) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var scope = services.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
            foreach (var client in Clients())
            {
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
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private static IEnumerable<OpenIddictApplicationDescriptor> Clients()
    {
        yield return new OpenIddictApplicationDescriptor
        {
            ClientId = ProofClients.CibaClientId,
            ClientSecret = ProofClients.CibaClientSecret,
            ClientType = ClientTypes.Confidential,
            Permissions =
            {
                Permissions.Endpoints.Token,
                MagicLinkCiba.Permission,
            },
        };

        yield return new OpenIddictApplicationDescriptor
        {
            ClientId = ProofClients.PublicClientId,
            ClientType = ClientTypes.Public,
            RedirectUris = { new Uri(ProofClients.PublicRedirectUri) },
            Permissions =
            {
                Permissions.Endpoints.Authorization,
                Permissions.Endpoints.DeviceAuthorization,
                Permissions.Endpoints.Token,
                Permissions.GrantTypes.AuthorizationCode,
                Permissions.GrantTypes.DeviceCode,
                Permissions.GrantTypes.RefreshToken,
                Permissions.ResponseTypes.Code,
                Permissions.Prefixes.Scope + Scopes.OfflineAccess,
            },
            Requirements = { Requirements.Features.ProofKeyForCodeExchange },
        };
    }
}
