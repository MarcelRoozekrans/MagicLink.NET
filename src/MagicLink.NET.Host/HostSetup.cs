using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.WebUtilities;
using OpenIddict.Abstractions;
using ZeroAlloc.Results;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace MagicLink.Host;

/// <summary>
/// The container's settings, checked: the host starts only from a setup without problems, and lists every problem in the
/// settings checked here at once, each named as the environment variable that sets it. The SMTP settings, the source's
/// file or query and the limits are checked later, by their options validation when the server starts, after these
/// checks pass.
/// </summary>
internal sealed class HostSetup
{
    private HostSetup(
        HostConfiguration configuration, Uri issuer, X509Certificate2 signing, X509Certificate2 encryption,
        IReadOnlyList<OpenIddictApplicationDescriptor> clients, IReadOnlyList<ApiSettings> apis, IReadOnlyList<IPAddress> proxies, IReadOnlyList<IPNetwork> proxyNetworks)
    {
        TrustedProxies = proxies;
        TrustedProxyNetworks = proxyNetworks;
        Configuration = configuration;
        Issuer = issuer;
        SigningCertificate = signing;
        EncryptionCertificate = encryption;
        Clients = clients;
        Apis = apis;
    }

    /// <summary>The settings as configured.</summary>
    public HostConfiguration Configuration { get; }

    /// <summary>The issuer.</summary>
    public Uri Issuer { get; }

    /// <summary>The certificate that signs tokens.</summary>
    public X509Certificate2 SigningCertificate { get; }

    /// <summary>The certificate that encrypts tokens.</summary>
    public X509Certificate2 EncryptionCertificate { get; }

    /// <summary>The applications that may sign people in, as OpenIddict registers them.</summary>
    public IReadOnlyList<OpenIddictApplicationDescriptor> Clients { get; }

    /// <summary>The APIs, each with its audience and the scopes it owns, the default one filled in.</summary>
    public IReadOnlyList<ApiSettings> Apis { get; }

    /// <summary>The proxies whose forwarded headers are trusted.</summary>
    public IReadOnlyList<IPAddress> TrustedProxies { get; }

    /// <summary>The networks of proxies whose forwarded headers are trusted.</summary>
    public IReadOnlyList<IPNetwork> TrustedProxyNetworks { get; }

    /// <summary>Whether any proxy is trusted, so the forwarded headers are applied.</summary>
    public bool TrustsProxies => TrustedProxies.Count > 0 || TrustedProxyNetworks.Count > 0;

    /// <summary>Whether who may sign in comes from a database rather than a file.</summary>
    public bool UsesSignInDatabase => HasDatabase(Configuration.SignInDatabase);

    /// <summary>Checks <paramref name="configuration"/>, and loads the certificates it names.</summary>
    public static Result<HostSetup> Read(HostConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var problems = new List<string>();
        var issuer = ReadIssuer(configuration.Issuer, problems);
        if (string.IsNullOrWhiteSpace(configuration.Store.ConnectionString))
        {
            problems.Add("Set MagicLink__Store__ConnectionString to the PostgreSQL database that holds MagicLink.NET's data.");
        }

        var signing = ReadCertificate(configuration.SigningCertificate, "SigningCertificate", "sign tokens", problems);
        var encryption = ReadCertificate(configuration.EncryptionCertificate, "EncryptionCertificate", "encrypt tokens", problems);
        CheckSource(configuration, problems);
        var apis = ReadApis(configuration.Apis, configuration.Clients, problems);
        var clients = ReadClients(configuration.Clients, configuration.Apis
            .SelectMany(static api => api.Scopes.Count == 0 ? new List<string> { api.Audience! } : api.Scopes)
            .OfType<string>()
            .Where(static scope => scope.Length > 0)
            .ToHashSet(StringComparer.Ordinal), problems);
        var proxies = ReadProxies(configuration.ForwardedHeaders.KnownProxies, problems);
        var proxyNetworks = ReadProxyNetworks(configuration.ForwardedHeaders.KnownNetworks, problems);

        if (problems.Count > 0)
        {
            signing?.Dispose();
            encryption?.Dispose();
            return Result<HostSetup>.Failure("MagicLink.NET cannot start:" + string.Concat(problems.Select(static problem => Environment.NewLine + "- " + problem)));
        }

        return Result<HostSetup>.Success(new HostSetup(configuration, issuer!, signing!, encryption!, clients, apis, proxies, proxyNetworks));
    }

    private static List<IPAddress> ReadProxies(List<string> values, List<string> problems)
    {
        var proxies = new List<IPAddress>();
        for (var i = 0; i < values.Count; i++)
        {
            if (IPAddress.TryParse(values[i], out var proxy))
            {
                proxies.Add(proxy);
            }
            else
            {
                problems.Add($"MagicLink__ForwardedHeaders__KnownProxies__{i} must be an IP address, such as 10.0.0.5, not '{values[i]}'.");
            }
        }

        return proxies;
    }

    private static List<IPNetwork> ReadProxyNetworks(List<string> values, List<string> problems)
    {
        var networks = new List<IPNetwork>();
        for (var i = 0; i < values.Count; i++)
        {
            if (IPNetwork.TryParse(values[i], out var network))
            {
                networks.Add(network);
            }
            else
            {
                problems.Add($"MagicLink__ForwardedHeaders__KnownNetworks__{i} must be a network in CIDR notation, such as 10.0.0.0/8, not '{values[i]}'.");
            }
        }

        return networks;
    }

    private static Uri? ReadIssuer(string? value, List<string> problems)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            problems.Add("Set MagicLink__Issuer to the address people and applications reach MagicLink.NET on, such as https://signin.example.com/.");
            return null;
        }

        if (!Uri.TryCreate(value, UriKind.Absolute, out var issuer)
            || !string.Equals(issuer.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal)
            || issuer.Query.Length > 0
            || issuer.Fragment.Length > 0)
        {
            problems.Add($"MagicLink__Issuer must be an absolute https address without a query, such as https://signin.example.com/, not '{value}'.");
            return null;
        }

        return issuer;
    }

    private static X509Certificate2? ReadCertificate(CertificateSettings settings, string name, string purpose, List<string> problems)
    {
        var path = $"MagicLink__{name}__Path";
        if (string.IsNullOrWhiteSpace(settings.Path))
        {
            problems.Add($"Set {path} to a PKCS#12 file, .pfx, with the certificate and private key to {purpose} with, and MagicLink__{name}__Password to its password.");
            return null;
        }

        X509Certificate2 certificate;
        try
        {
            certificate = X509CertificateLoader.LoadPkcs12FromFile(settings.Path, settings.Password);
        }
        catch (Exception exception) when (exception is CryptographicException or IOException or UnauthorizedAccessException)
        {
            problems.Add($"{path} names '{settings.Path}', which cannot be read as a PKCS#12 file with MagicLink__{name}__Password: {exception.Message}");
            return null;
        }

        if (!certificate.HasPrivateKey)
        {
            certificate.Dispose();
            problems.Add($"{path} names '{settings.Path}', a certificate without its private key, so MagicLink.NET cannot {purpose} with it.");
            return null;
        }

        return certificate;
    }

    private static void CheckSource(HostConfiguration configuration, List<string> problems)
    {
        var file = !string.IsNullOrWhiteSpace(configuration.SignInFile.Path);
        var database = HasDatabase(configuration.SignInDatabase);
        if (file && database)
        {
            problems.Add("Set only one source of who may sign in: MagicLink__SignInFile__Path, or MagicLink__SignInDatabase__ConnectionString with MagicLink__SignInDatabase__Query, not both.");
        }
        else if (!file && !database)
        {
            problems.Add("Set MagicLink__SignInFile__Path to the file of who may sign in, or MagicLink__SignInDatabase__ConnectionString and MagicLink__SignInDatabase__Query to read them from a PostgreSQL database.");
        }
    }

    private static bool HasDatabase(MagicLinkSignInDatabaseOptions options) =>
        !string.IsNullOrWhiteSpace(options.ConnectionString) || !string.IsNullOrWhiteSpace(options.Query);

    private static List<OpenIddictApplicationDescriptor> ReadClients(List<ClientSettings> clients, HashSet<string> apiScopes, List<string> problems)
    {
        var descriptors = new List<OpenIddictApplicationDescriptor>(clients.Count);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < clients.Count; index++)
        {
            var descriptor = ReadClient(clients[index], $"MagicLink__Clients__{index}__", seen, apiScopes, problems);
            if (descriptor is not null)
            {
                descriptors.Add(descriptor);
            }
        }

        return descriptors;
    }

    private static OpenIddictApplicationDescriptor? ReadClient(ClientSettings client, string prefix, HashSet<string> seen, HashSet<string> apiScopes, List<string> problems)
    {
        var count = problems.Count;
        if (string.IsNullOrWhiteSpace(client.ClientId))
        {
            problems.Add($"Set {prefix}ClientId to the application's client id.");
        }
        else if (!seen.Add(client.ClientId))
        {
            problems.Add($"{prefix}ClientId is '{client.ClientId}', which an earlier client already has.");
        }

        var confidential = !string.IsNullOrEmpty(client.ClientSecret);
        var descriptor = new OpenIddictApplicationDescriptor
        {
            ClientId = client.ClientId,
            ClientSecret = confidential ? client.ClientSecret : null,
            ClientType = confidential ? ClientTypes.Confidential : ClientTypes.Public,
            DisplayName = string.IsNullOrWhiteSpace(client.DisplayName) ? null : client.DisplayName,
            Permissions = { Permissions.Endpoints.Token },
        };

        if (client.RedirectUris.Count > 0)
        {
            descriptor.Permissions.UnionWith([Permissions.Endpoints.Authorization, Permissions.GrantTypes.AuthorizationCode, Permissions.ResponseTypes.Code]);
            descriptor.Requirements.Add(Requirements.Features.ProofKeyForCodeExchange);
        }
        else if (!client.DeviceFlow && !client.Ciba)
        {
            problems.Add($"Set {prefix}RedirectUris__0 to the address MagicLink.NET sends the person back to with the authorization code, {prefix}DeviceFlow to true for a CLI that signs in with a user code, or {prefix}Ciba to true for a client that asks a person to approve an action.");
        }

        if (client.DeviceFlow)
        {
            descriptor.Permissions.UnionWith([Permissions.Endpoints.DeviceAuthorization, Permissions.GrantTypes.DeviceCode]);
        }

        if (client.Ciba)
        {
            if (!confidential)
            {
                problems.Add($"{prefix}Ciba is true, but {prefix}ClientSecret is not set. CIBA needs a confidential client: set {prefix}ClientSecret.");
            }

            descriptor.Permissions.Add(MagicLinkCiba.Permission);
        }

        for (var index = 0; index < client.RedirectUris.Count; index++)
        {
            if (ReadRedirectUri(client.RedirectUris[index], $"{prefix}RedirectUris__{index}", problems) is { } redirect)
            {
                descriptor.RedirectUris.Add(redirect);
            }
        }

        for (var index = 0; index < client.Scopes.Count; index++)
        {
            AddScope(descriptor, client.Scopes[index], $"{prefix}Scopes__{index}", apiScopes, problems);
        }

        return problems.Count == count ? descriptor : null;
    }

    private static Uri? ReadRedirectUri(string value, string setting, List<string> problems)
    {
        // On Linux a path such as /callback parses as an absolute file URI, which is no address to redirect to.
        if (!Uri.TryCreate(value, UriKind.Absolute, out var redirect) || redirect.IsFile || redirect.Fragment.Length > 0)
        {
            problems.Add($"{setting} must be an absolute address without a fragment, not '{value}'.");
        }
        else if (!string.Equals(redirect.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal)
            && !(string.Equals(redirect.Scheme, Uri.UriSchemeHttp, StringComparison.Ordinal) && redirect.IsLoopback))
        {
            // The redirect carries the authorization code, so plain http is only for a callback on the same machine,
            // as a CLI uses (RFC 9700, section 2.6).
            problems.Add($"{setting} must use https, or http on localhost or a loopback address: '{value}'.");
        }
        else if (HasIssParameter(redirect))
        {
            // MagicLink.NET adds the issuer as iss to the redirect (RFC 9207), so OpenIddict refuses a redirect that has one.
            problems.Add($"{setting} must not have an iss parameter in its query, which MagicLink.NET adds itself: '{value}'.");
        }
        else
        {
            return redirect;
        }

        return null;
    }

    private static bool HasIssParameter(Uri redirect) =>
        QueryHelpers.ParseQuery(redirect.Query).ContainsKey(Parameters.Iss);

    private static void AddScope(OpenIddictApplicationDescriptor descriptor, string scope, string setting, HashSet<string> apiScopes, List<string> problems)
    {
        switch (scope)
        {
            case Scopes.OpenId:
                // Every client may ask for openid; OpenIddict needs no permission for it.
                break;

            case Scopes.Email:
                descriptor.Permissions.Add(Permissions.Scopes.Email);
                break;

            case Scopes.OfflineAccess:
                descriptor.Permissions.Add(Permissions.Prefixes.Scope + Scopes.OfflineAccess);
                descriptor.Permissions.Add(Permissions.GrantTypes.RefreshToken);
                break;

            default:
                if (apiScopes.Contains(scope))
                {
                    descriptor.Permissions.Add(Permissions.Prefixes.Scope + scope);
                }
                else
                {
                    problems.Add($"{setting} is '{scope}'; a client may ask for {Scopes.Email} and {Scopes.OfflineAccess}, besides {Scopes.OpenId} and the scopes of the APIs in MagicLink__Apis.");
                }

                break;
        }
    }

    private static List<ApiSettings> ReadApis(List<ApiSettings> apis, List<ClientSettings> clients, List<string> problems)
    {
        var result = new List<ApiSettings>(apis.Count);
        var audiences = new HashSet<string>(StringComparer.Ordinal);
        var owners = new Dictionary<string, string>(StringComparer.Ordinal);
        var clientIds = clients
            .Where(static client => !string.IsNullOrWhiteSpace(client.ClientId))
            .Select(static client => client.ClientId!)
            .ToHashSet(StringComparer.Ordinal);
        for (var index = 0; index < apis.Count; index++)
        {
            var prefix = $"MagicLink__Apis__{index}__";
            var audience = apis[index].Audience;
            if (string.IsNullOrWhiteSpace(audience))
            {
                problems.Add($"Set {prefix}Audience to the audience the API checks in aud.");
                continue;
            }

            if (audience.AsSpan().Trim('/').IsEmpty)
            {
                problems.Add($"{prefix}Audience is '{audience}', which is not a valid audience.");
                continue;
            }

            if (DiffersByOneSlashOrEqual(audiences, audience))
            {
                problems.Add($"{prefix}Audience is '{audience}', which an earlier API already has, with or without one trailing slash.");
            }

            audiences.Add(audience);
            if (DiffersByOneSlashOrEqual(clientIds, audience))
            {
                problems.Add($"{prefix}Audience is '{audience}', which is also a client's ID, with or without a trailing slash.");
            }

            var scopes = apis[index].Scopes.Count == 0 ? [audience] : apis[index].Scopes;
            if (CheckApiScopes(scopes, apis[index].Scopes.Count == 0, prefix, audience, owners, problems))
            {
                result.Add(new ApiSettings { Audience = audience, Scopes = [.. scopes] });
            }
        }

        return result;
    }

    private static bool DiffersByOneSlashOrEqual(HashSet<string> known, string value)
        => known.Contains(value)
            || known.Contains(value + '/')
            || (value.EndsWith('/') && known.Contains(value[..^1]));

    private static bool CheckApiScopes(List<string> scopes, bool isDefault, string prefix, string audience, Dictionary<string, string> owners, List<string> problems)
    {
        var valid = true;
        for (var s = 0; s < scopes.Count; s++)
        {
            var scope = scopes[s];
            var setting = isDefault ? $"{prefix}Audience, used as the API's scope" : $"{prefix}Scopes__{s}";
            if (scope is null || !IsScopeToken(scope))
            {
                problems.Add($"{setting} is '{scope}', which is not a valid OAuth scope token (RFC 6749, section 3.3).");
                valid = false;
            }
            else if (scope is Scopes.OpenId or Scopes.Email or Scopes.OfflineAccess)
            {
                problems.Add($"{setting} is '{scope}', one of MagicLink.NET's own scopes.");
                valid = false;
            }
            else if (!owners.TryAdd(scope, audience))
            {
                problems.Add($"{setting} is '{scope}', which another API, or this one, already has.");
                valid = false;
            }
        }

        return valid;
    }

    // A scope token as in RFC 6749, section 3.3: printable ASCII without space, double quote and backslash.
    private static bool IsScopeToken(string scope)
    {
        if (scope.Length == 0)
        {
            return false;
        }

        foreach (var c in scope)
        {
            if (!(c == 0x21 || (c >= 0x23 && c <= 0x5B) || (c >= 0x5D && c <= 0x7E)))
            {
                return false;
            }
        }

        return true;
    }
}
