using System.Net;
using System.Security.Claims;
using System.Text.Json;
using MagicLink.PostgreSql.Tests;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace MagicLink.Tests.SignIn;

/// <summary>
/// MagicLink.NET on PostgreSQL and an OpenID Connect client application, both in memory. The application uses ASP.NET
/// Core's own OpenID Connect handler, so it speaks OIDC as any application would.
/// </summary>
/// <remarks>
/// <see cref="Mailbox"/> replaces the SMTP sender and catches the link and code; the emails reach it in the background,
/// as they would reach a mail server. A test class signs the same people in many times, so these hosts allow far more
/// emails per address than the default; <see cref="DefaultLimitSignInHosts"/> keeps the default.
/// </remarks>
public class SignInHosts : IAsyncLifetime
{
    public const string ClientId = "test-app";

    /// <summary>A command-line tool that signs people in with the device authorization grant.</summary>
    public const string CliClientId = "test-cli";

    /// <summary>A client with the authorization code flow that is allowed no API scope.</summary>
    public const string NarrowClientId = "test-narrow";

    /// <summary>A confidential client allowed CIBA, with <see cref="CibaSecret"/>.</summary>
    public const string CibaClientId = "test-ciba";

    /// <summary>A confidential client that is not allowed CIBA.</summary>
    public const string NoCibaClientId = "test-no-ciba";

    /// <summary>A public client that has the CIBA permission.</summary>
    public const string PublicCibaClientId = "test-public-ciba";

    /// <summary>The secret of the confidential test clients.</summary>
    public const string CibaSecret = "ciba-secret";

    /// <summary>The person who signs in, written as a person might type it.</summary>
    public const string Person = " Person@Example.com ";

    /// <summary>The same address as MagicLink.NET keeps it.</summary>
    public const string NormalizedPerson = "person@example.com";

    /// <summary>A person the file lists with one group, <c>readers</c>.</summary>
    public const string OneGroupPerson = "one-group@example.com";

    /// <summary>A person the file lists without groups.</summary>
    public const string NoGroupsPerson = "no-groups@example.com";

    /// <summary>A person the file lists until a test takes them out.</summary>
    public const string RemovedLaterPerson = "removed-later@example.com";

    /// <summary>A second person the file lists until a test takes them out.</summary>
    public const string LeavesLaterPerson = "leaves-later@example.com";

    /// <summary>An address the file does not list.</summary>
    public const string UnlistedPerson = "unlisted@example.com";

    /// <summary>An API registered without scopes, so with one scope of the same name.</summary>
    public const string OrdersApi = "orders-api";

    /// <summary>An API registered with two scopes; only <see cref="ClientId"/> is allowed them.</summary>
    public const string LedgerApi = "ledger-api";
    public const string LedgerRead = "ledger.read";
    public const string LedgerWrite = "ledger.write";

    /// <summary>The groups of <see cref="Person"/> in the file.</summary>
    public static readonly string[] PersonGroups = ["readers", "writers"];

    public static readonly Uri MagicLink = new("https://magiclink.test/");
    public static readonly Uri App = new("https://app.test/");
    public static readonly Uri AppCallback = new(App, "signin-oidc");

    // Test hosts read no settings files, so they need no file watchers; machines limit how many a user may have.
    private static readonly string[] HostArgs = ["--hostBuilder:reloadConfigOnChange=false"];
    private static readonly string[] ReaderGroups = ["readers"];

    private readonly PostgresDatabase _database = new();
    private readonly string _directory = Directory.CreateTempSubdirectory("magiclink-signin-hosts-").FullName;
    private readonly List<string> _listed = [NormalizedPerson, OneGroupPerson, NoGroupsPerson, RemovedLaterPerson, LeavesLaterPerson];
    private readonly Dictionary<string, string[]> _movedTo = new(StringComparer.Ordinal);
    private WebApplication? _magicLink;
    private WebApplication? _app;

    /// <summary>The sign-in emails MagicLink.NET sent.</summary>
    internal Mailbox Mailbox { get; } = new();

    /// <summary>
    /// How many sign-in emails MagicLink.NET queued so far. The page queues an email before it answers, so unlike
    /// <see cref="Mailbox"/>, which the email reaches later, this shows straight after an answer whether an email was asked for.
    /// </summary>
    internal int Queued => MagicLinkServices.GetRequiredService<SignInMailQueue>().Queued;

    /// <summary>How many sign-in emails an address gets in the window, or null for the default.</summary>
    protected virtual int? MaxEmailsPerAddress => 1_000;

    /// <summary>
    /// The IP address MagicLink.NET sees requests come from, or null for none, as a test server in memory gives, which the
    /// per-client sign-in limit does not count.
    /// </summary>
    internal IPAddress? ClientAddress { get; set; }

    /// <summary>What MagicLink.NET logged.</summary>
    internal ListLoggerProvider Logs { get; } = new();

    /// <summary>MagicLink.NET's clock, which a test can move forward.</summary>
    internal TestClock Clock { get; } = new();

    /// <summary>MagicLink.NET's services, to put a sign-in request in the store as only a damaged store would hold it.</summary>
    internal IServiceProvider MagicLinkServices
    {
        get
        {
            _ = _database.ConnectionString; // Skips, or fails in CI, without a database.
            return _magicLink!.Services;
        }
    }

    /// <summary>A fresh browser, without cookies, that can reach both hosts.</summary>
    public Browser NewBrowser() => NewBrowser(alias: null);

    /// <summary>
    /// A fresh browser that also reaches MagicLink.NET under <paramref name="alias"/>, as a request with a forged Host
    /// header would.
    /// </summary>
    public Browser NewBrowser(string? alias)
    {
        _ = _database.ConnectionString; // Skips, or fails in CI, without a database.
        var hosts = new Dictionary<string, HttpMessageHandler>(StringComparer.Ordinal)
        {
            [MagicLink.Host] = _magicLink!.GetTestServer().CreateHandler(),
            [App.Host] = _app!.GetTestServer().CreateHandler(),
        };
        if (alias is not null)
        {
            hosts[alias] = hosts[MagicLink.Host];
        }

        return new Browser(hosts);
    }

    /// <summary>The file that says who may sign in, as a checkout of a git repository would hold it.</summary>
    private string PeopleFile => Path.Combine(_directory, "people.json");

    /// <summary>Takes <paramref name="email"/> out of the file, as a new commit would.</summary>
    internal async Task RemoveFromFileAsync(string email)
    {
        _listed.Remove(email);
        await WritePeopleFileAsync();
    }

    /// <summary>Gives <paramref name="email"/> other groups in the file, as a new commit would.</summary>
    internal async Task MoveToGroupsAsync(string email, params string[] groups)
    {
        _movedTo[email] = groups;
        await WritePeopleFileAsync();
    }

    /// <summary>
    /// Makes the API with <paramref name="audience"/> own <paramref name="scope"/>, as an operator who moved it in code or
    /// settings would, until the result is disposed. Only a test needs it: a host registers its APIs once at start-up.
    /// </summary>
    internal IDisposable MoveScope(string scope, string audience)
    {
        var registry = MagicLinkServices.GetRequiredService<ApiRegistry>();
        var map = (Dictionary<string, string>)typeof(ApiRegistry)
            .GetField("_audienceByScope", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .GetValue(registry)!;
        var before = map[scope];
        map[scope] = audience;
        return new Undo(() => map[scope] = before);
    }

    /// <summary>
    /// Makes the API with <paramref name="audience"/> own <paramref name="scope"/>, which no API owned, until the result is
    /// disposed: an operator who gave an existing scope to an API.
    /// </summary>
    internal IDisposable AssignScope(string scope, string audience)
    {
        var registry = MagicLinkServices.GetRequiredService<ApiRegistry>();
        var map = (Dictionary<string, string>)typeof(ApiRegistry)
            .GetField("_audienceByScope", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .GetValue(registry)!;
        map.Add(scope, audience);
        return new Undo(() => map.Remove(scope));
    }

    private readonly System.Collections.Concurrent.ConcurrentQueue<Func<string, Task>> _races = new();

    /// <summary>How many armed races made their update meet a concurrency conflict.</summary>
#pragma warning disable CA1051, SA1401 // a counter the racing manager increments with Interlocked
    internal int RaceConflicts;
#pragma warning restore CA1051, SA1401

    /// <summary>
    /// Arms a race: the next update of a token entry first runs <paramref name="race"/> with the entry's id, which
    /// changes the same entry elsewhere, so that update meets a real concurrency conflict.
    /// </summary>
    internal void RaceNextTokenUpdate(Func<string, Task> race) => _races.Enqueue(race);

    /// <summary>The next armed race, once; null when none is armed.</summary>
    internal Func<string, Task>? TakeRace() => _races.TryDequeue(out var race) ? race : null;

    /// <summary>How many token entries were written through MagicLink.NET's token manager.</summary>
#pragma warning disable CA1051, SA1401 // counters the racing manager increments with Interlocked
    internal int TokenUpdates;
#pragma warning restore CA1051, SA1401

    /// <summary>Runs once during the next look-up in the source of who may sign in, when set.</summary>
    internal Action? DuringNextLookUp { get; set; }

    /// <summary>Changes a token entry the way another request would: in a scope of its own.</summary>
    internal async Task ChangeTokenAsync(string id, Action<OpenIddictTokenDescriptor> change)
    {
        await using var scope = MagicLinkServices.CreateAsyncScope();
        var tokens = scope.ServiceProvider.GetRequiredService<IOpenIddictTokenManager>();
        var token = await tokens.FindByIdAsync(id) ?? throw new InvalidOperationException("The token entry is gone.");
        var descriptor = new OpenIddictTokenDescriptor();
        await tokens.PopulateAsync(descriptor, token);
        change(descriptor);
        await tokens.UpdateAsync(token, descriptor);
    }

    private sealed class Undo(Action action) : IDisposable
    {
        public void Dispose() => action();
    }

    public async ValueTask InitializeAsync()
    {
        await WritePeopleFileAsync();
        await _database.InitializeAsync();
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(PostgresDatabase.Variable)))
        {
            return;
        }

        _magicLink = BuildMagicLink(_database.ConnectionString);
        await _magicLink.StartAsync();
        await RegisterClientAsync(_magicLink.Services);

        _app = BuildApp(_magicLink.GetTestServer().CreateHandler());
        await _app.StartAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (_app is not null)
        {
            await _app.DisposeAsync();
        }

        if (_magicLink is not null)
        {
            await _magicLink.DisposeAsync();
        }

        await _database.DisposeAsync();
        Directory.Delete(_directory, recursive: true);
        GC.SuppressFinalize(this);
    }

    private async Task WritePeopleFileAsync()
    {
        var people = _listed.Select(email => email switch
        {
            _ when _movedTo.TryGetValue(email, out var moved) => new Dictionary<string, object>(StringComparer.Ordinal) { ["email"] = email, ["groups"] = moved },
            NormalizedPerson => new Dictionary<string, object>(StringComparer.Ordinal) { ["email"] = "Person@Example.com", ["groups"] = PersonGroups },
            OneGroupPerson => new Dictionary<string, object>(StringComparer.Ordinal) { ["email"] = email, ["groups"] = ReaderGroups },
            _ => new Dictionary<string, object>(StringComparer.Ordinal) { ["email"] = email },
        });
        var previous = File.Exists(PeopleFile) ? File.GetLastWriteTimeUtc(PeopleFile) : DateTime.UtcNow;
        await File.WriteAllTextAsync(PeopleFile, JsonSerializer.Serialize(new { people }));

        // A newer time, as a checkout of a new commit gives the file, also when this runs within the clock's resolution.
        File.SetLastWriteTimeUtc(PeopleFile, previous.AddSeconds(1));
    }

    private int _lookUps;

    /// <summary>How many times the sign-in source was asked about an address.</summary>
    internal int LookUps => Volatile.Read(ref _lookUps);

    private void CountLookUps(IServiceCollection services)
    {
        var inner = services.Last(static d => d.ServiceType == typeof(ISignInSource));
        var innerType = inner.ImplementationType ?? throw new InvalidOperationException("The sign-in source must be registered by type.");
        services.Remove(inner);
        services.AddSingleton<ISignInSource>(sp => new CountingSource((ISignInSource)ActivatorUtilities.CreateInstance(sp, innerType), this));
    }

    private sealed class CountingSource(ISignInSource inner, SignInHosts hosts) : ISignInSource
    {
        public ValueTask<SignInAccess> LookUpAsync(string email, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref hosts._lookUps);
            var during = hosts.DuringNextLookUp;
            hosts.DuringNextLookUp = null;
            during?.Invoke();
            return inner.LookUpAsync(email, cancellationToken);
        }
    }

    private WebApplication BuildMagicLink(string connectionString)
    {
        var builder = WebApplication.CreateSlimBuilder(HostArgs);
        builder.WebHost.UseTestServer(server => server.BaseAddress = MagicLink);

        builder.Services.AddOpenIddict()
            .AddCore(options => options.UsePostgreSql(store => store.ConnectionString = connectionString))
            .AddMagicLinkServer(server => server.SetIssuer(MagicLink).AddEphemeralEncryptionKey().AddEphemeralSigningKey());
        RacingTokenManager.Register(builder.Services, this);
        builder.Services.AddMagicLinkSignInFile(options => options.Path = PeopleFile);
        builder.Services.AddMagicLinkApi(OrdersApi);
        builder.Services.AddMagicLinkApi(LedgerApi, LedgerRead, LedgerWrite);
        CountLookUps(builder.Services);
        builder.Services.AddSingleton<ISignInMessageSender>(Mailbox);
        builder.Services.AddSingleton<IApprovalMessageSender>(Mailbox);
        builder.Services.AddSingleton<TimeProvider>(Clock);
        builder.Logging.AddProvider(Logs);

        // The minimum answer time has tests of its own, on a clock they move; here it would only slow every sign-in down.
        builder.Services.Configure<MagicLinkOptions>(static options => options.MinimumAnswerTime = TimeSpan.Zero);
        if (MaxEmailsPerAddress is { } maxEmails)
        {
            builder.Services.Configure<MagicLinkOptions>(options => options.MaxEmailsPerAddress = maxEmails);
        }

        var app = builder.Build();
        app.Use((context, next) =>
        {
            context.Connection.RemoteIpAddress = ClientAddress;
            return next(context);
        });
        app.UseAuthentication();
        app.MapMagicLinkEndpoints();
        return app;
    }

    private static async Task RegisterClientAsync(IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
        await manager.CreateAsync(new OpenIddictApplicationDescriptor
        {
            ClientId = ClientId,
            ClientType = ClientTypes.Public,
            RedirectUris = { AppCallback },
            Permissions =
            {
                Permissions.Endpoints.Authorization,
                Permissions.Endpoints.Token,
                Permissions.GrantTypes.AuthorizationCode,
                Permissions.GrantTypes.RefreshToken,
                Permissions.ResponseTypes.Code,
                Permissions.Scopes.Email,
                Permissions.Prefixes.Scope + OrdersApi,
                Permissions.Prefixes.Scope + LedgerRead,
                Permissions.Prefixes.Scope + LedgerWrite,
            },
            Requirements = { Requirements.Features.ProofKeyForCodeExchange },
        });
        await manager.CreateAsync(new OpenIddictApplicationDescriptor
        {
            ClientId = NarrowClientId,
            ClientType = ClientTypes.Public,
            RedirectUris = { AppCallback },
            Permissions =
            {
                Permissions.Endpoints.Authorization,
                Permissions.Endpoints.Token,
                Permissions.GrantTypes.AuthorizationCode,
                Permissions.GrantTypes.RefreshToken,
                Permissions.ResponseTypes.Code,
                Permissions.Scopes.Email,
            },
            Requirements = { Requirements.Features.ProofKeyForCodeExchange },
        });
        await RegisterCibaClientsAsync(manager);
        await manager.CreateAsync(new OpenIddictApplicationDescriptor
        {
            ClientId = CliClientId,
            ClientType = ClientTypes.Public,
            Permissions =
            {
                Permissions.Endpoints.DeviceAuthorization,
                Permissions.Endpoints.Token,
                Permissions.GrantTypes.DeviceCode,
                Permissions.GrantTypes.RefreshToken,
                Permissions.Scopes.Email,
                Permissions.Prefixes.Scope + OrdersApi,
                Permissions.Prefixes.Scope + LedgerWrite,
            },
        });
    }

    private static async Task RegisterCibaClientsAsync(IOpenIddictApplicationManager manager)
    {
        await manager.CreateAsync(new OpenIddictApplicationDescriptor
        {
            ClientId = CibaClientId,
            ClientSecret = CibaSecret,
            ClientType = ClientTypes.Confidential,
            Permissions = { Permissions.Endpoints.Token, MagicLinkCiba.Permission },
        });
        await manager.CreateAsync(new OpenIddictApplicationDescriptor
        {
            ClientId = NoCibaClientId,
            ClientSecret = CibaSecret,
            ClientType = ClientTypes.Confidential,
            Permissions = { Permissions.Endpoints.Token },
        });
        await manager.CreateAsync(new OpenIddictApplicationDescriptor
        {
            ClientId = PublicCibaClientId,
            ClientType = ClientTypes.Public,
            Permissions = { Permissions.Endpoints.Token, MagicLinkCiba.Permission },
        });
    }

    private static WebApplication BuildApp(HttpMessageHandler magicLink)
    {
        var builder = WebApplication.CreateSlimBuilder(HostArgs);
        builder.WebHost.UseTestServer(server => server.BaseAddress = App);

        builder.Services.AddAuthentication(options =>
            {
                options.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
                options.DefaultChallengeScheme = OpenIdConnectDefaults.AuthenticationScheme;
            })
            .AddCookie()
            .AddOpenIdConnect(options =>
            {
                options.Authority = MagicLink.ToString();
                options.BackchannelHttpHandler = magicLink;
                options.ClientId = ClientId;
                options.ResponseType = "code";
                options.ResponseMode = "query"; // The test browser follows redirects; it does not post forms.
                options.UsePkce = true;
                options.Scope.Clear();
                options.Scope.Add(Scopes.OpenId);
                options.Scope.Add(Scopes.Email);
                options.GetClaimsFromUserInfoEndpoint = true;
                options.MapInboundClaims = false;
                options.SaveTokens = true;
            });
        builder.Services.AddAuthorization();

        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapGet("/me", new RequestDelegate(MeAsync)).RequireAuthorization();
        return app;
    }

    /// <summary>What the application knows about the signed-in person, and the tokens it received.</summary>
    private static async Task MeAsync(HttpContext context)
    {
        var user = context.User;
        var me = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            [Claims.Subject] = user.FindFirstValue(Claims.Subject),
            [Claims.Email] = user.FindFirstValue(Claims.Email),
            [Claims.EmailVerified] = user.FindFirstValue(Claims.EmailVerified),
            ["id_token"] = await context.GetTokenAsync("id_token"),
            ["access_token"] = await context.GetTokenAsync("access_token"),
        };
        context.Response.ContentType = "application/json";
        await JsonSerializer.SerializeAsync(context.Response.Body, me, cancellationToken: context.RequestAborted);
    }
}
