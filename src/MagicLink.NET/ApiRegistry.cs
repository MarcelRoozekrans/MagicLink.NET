using Microsoft.Extensions.DependencyInjection;
using OpenIddict.Abstractions;
using OpenIddict.Server;

namespace MagicLink;

/// <summary>
/// The APIs a host registered in code, with the scope-to-audience map built from them, in memory: no scope entity is
/// written to the OpenIddict store. A later change reads it to set a token's audiences from its scopes.
/// </summary>
internal sealed class ApiRegistry
{
    private static readonly string[] Reserved = [OpenIddictConstants.Scopes.OpenId, OpenIddictConstants.Scopes.Email, OpenIddictConstants.Scopes.OfflineAccess];

    private readonly Lock _gate = new();
    private readonly Dictionary<string, string> _audienceByKey = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _audienceByScope = new(StringComparer.Ordinal);

    /// <summary>The scope names of all registered APIs.</summary>
    public IReadOnlyCollection<string> Scopes
    {
        get
        {
            lock (_gate)
            {
                return [.. _audienceByScope.Keys];
            }
        }
    }

    /// <summary>The audience of the API a scope belongs to, or <see langword="null"/> when no API owns it.</summary>
    public string? AudienceOf(string scope)
    {
        lock (_gate)
        {
            return _audienceByScope.GetValueOrDefault(scope);
        }
    }

    /// <summary>The distinct audiences of the APIs that own <paramref name="scopes"/>; scopes of no API add none.</summary>
    public string[] AudiencesOf(IEnumerable<string> scopes)
    {
        lock (_gate)
        {
            return [.. scopes.Select(s => _audienceByScope.GetValueOrDefault(s)).OfType<string>().Distinct(StringComparer.Ordinal)];
        }
    }

    /// <summary>The registry of a service collection, created on first use.</summary>
    public static ApiRegistry Of(IServiceCollection services)
    {
        var descriptor = services.FirstOrDefault(static d => d.ServiceType == typeof(ApiRegistry));
        if (descriptor?.ImplementationInstance is ApiRegistry existing)
        {
            return existing;
        }

        var created = new ApiRegistry();
        services.AddSingleton(created);
        return created;
    }

    /// <summary>Whether <paramref name="scope"/> is a scope token as in RFC 6749, section 3.3.</summary>
    public static bool IsScopeToken(string scope)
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

    /// <summary>Checks an API and adds it; throws and changes nothing when it is refused.</summary>
    public IReadOnlyList<string> Add(string audience, IEnumerable<string>? scopes)
    {
        if (string.IsNullOrWhiteSpace(audience))
        {
            throw new ArgumentException("An API needs an audience.", nameof(audience));
        }

        if (audience.AsSpan().Trim('/').IsEmpty)
        {
            throw new ArgumentException($"The audience '{audience}' is not a valid audience.", nameof(audience));
        }

        List<string> names = scopes is null ? [] : [.. scopes];
        if (names.Count == 0)
        {
            names.Add(audience);
        }

        lock (_gate)
        {
            if (_audienceByKey.ContainsKey(audience)
                || _audienceByKey.ContainsKey(audience + '/')
                || (audience.EndsWith('/') && _audienceByKey.ContainsKey(audience[..^1])))
            {
                throw new ArgumentException($"The audience '{audience}' is already registered by another API, with or without one trailing slash.", nameof(audience));
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var scope in names)
            {
                if (scope is null || !IsScopeToken(scope))
                {
                    throw new ArgumentException($"The scope '{scope}' of the API '{audience}' is not a valid OAuth scope token (RFC 6749, section 3.3).", nameof(scopes));
                }

                if (Array.IndexOf(Reserved, scope) >= 0)
                {
                    throw new ArgumentException($"The scope '{scope}' of the API '{audience}' is one of MagicLink.NET's own scopes.", nameof(scopes));
                }

                if (_audienceByScope.ContainsKey(scope) || !seen.Add(scope))
                {
                    throw new ArgumentException($"The scope '{scope}' is used by two APIs, or twice by '{audience}'.", nameof(scopes));
                }
            }

            _audienceByKey[audience] = audience;
            foreach (var scope in names)
            {
                _audienceByScope[scope] = audience;
            }
        }

        return names;
    }
}
