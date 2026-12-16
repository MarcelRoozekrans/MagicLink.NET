using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using MagicLink.Tests.SignIn;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using OpenIddict.Abstractions;
using static MagicLink.Tests.SignIn.Oidc;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace MagicLink.Tests.JwtBearer;

// docs/specs/magiclink-net-issue-access-tokens-with-an-audience-for-an-api.md, criterion 7: a standard ASP.NET Core JWT bearer
// API accepts the access tokens issued for its audience and refuses everything else (issue #141).
public sealed class JwtBearerApiTests(SignInHosts hosts) : IClassFixture<SignInHosts>, IAsyncLifetime
{
    private static readonly Uri OrdersApiAddress = new("https://orders.test/");
    private readonly ConcurrentQueue<Exception> _failures = new();
    private WebApplication? _api;

    public async ValueTask InitializeAsync()
    {
        // Without a database the hosts did not start; the tests skip, or fail in CI, when they ask for the services.
        IServiceProvider services;
        try
        {
            services = hosts.MagicLinkServices;
        }
        catch (Exception) when (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(PostgresDatabaseVariable)))
        {
            return;
        }

        var magicLink = ((TestServer)services.GetRequiredService<IServer>()).CreateHandler();
        _api = BuildApi(magicLink, _failures);
        await _api.StartAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (_api is not null)
        {
            await _api.DisposeAsync();
        }
    }

    [Fact]
    public async Task The_api_accepts_an_access_token_issued_for_its_audience()
    {
        using var tokens = await SignInAsync(SignInHosts.ClientId, "openid orders-api");

        using var response = await CallAsync(tokens.RootElement.GetProperty("access_token").GetString()!);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task The_api_rejects_an_access_token_issued_for_another_api()
    {
        using var tokens = await SignInAsync(SignInHosts.ClientId, "openid ledger.read");

        using var response = await CallAsync(tokens.RootElement.GetProperty("access_token").GetString()!);

        AssertRefused(response, typeof(SecurityTokenInvalidAudienceException));
    }

    [Fact]
    public async Task The_api_rejects_an_access_token_without_an_audience()
    {
        using var tokens = await SignInAsync(SignInHosts.ClientId, "openid email");

        using var response = await CallAsync(tokens.RootElement.GetProperty("access_token").GetString()!);

        AssertRefused(response, typeof(SecurityTokenInvalidAudienceException));
    }

    [Fact]
    public async Task The_api_rejects_an_id_token_whose_audience_is_its_audience()
    {
        await RegisterClientNamedAfterTheApiAsync();
        using var tokens = await SignInAsync(SignInHosts.OrdersApi, "openid");
        var idToken = tokens.RootElement.GetProperty("id_token").GetString()!;
        using var payload = Payload(idToken);
        Assert.Equal(SignInHosts.OrdersApi, payload.RootElement.GetProperty("aud").GetString());

        using var response = await CallAsync(idToken);

        AssertRefused(response, typeof(SecurityTokenInvalidTypeException));
    }

    [Fact]
    public async Task The_api_rejects_a_call_without_a_token()
    {
        using var response = await CallAsync(null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    // A bare 401 also comes from a bad signature, key or lifetime: check that the validation failed for the audience or the token type.
    private void AssertRefused(HttpResponseMessage response, Type failure)
    {
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains(_failures, exception => exception.GetType() == failure);
        Assert.All(_failures, exception => Assert.IsType(failure, exception));
    }

    private const string PostgresDatabaseVariable = MagicLink.PostgreSql.Tests.PostgresDatabase.Variable;

    private static WebApplication BuildApi(HttpMessageHandler magicLink, ConcurrentQueue<Exception> failures)
    {
        var builder = WebApplication.CreateSlimBuilder(["--hostBuilder:reloadConfigOnChange=false"]);
        builder.WebHost.UseTestServer(server => server.BaseAddress = OrdersApiAddress);
        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.Authority = SignInHosts.MagicLink.ToString();
                options.Audience = SignInHosts.OrdersApi;
                options.BackchannelHttpHandler = magicLink;
                options.MapInboundClaims = false;
                options.Events = new JwtBearerEvents
                {
                    OnAuthenticationFailed = context =>
                    {
                        failures.Enqueue(context.Exception);
                        return Task.CompletedTask;
                    },
                };
                options.TokenValidationParameters.ValidTypes = ["at+jwt"];
            });
        builder.Services.AddAuthorization();

        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapGet("/orders", new RequestDelegate(static context => context.Response.WriteAsync("orders"))).RequireAuthorization();
        return app;
    }

    private async Task<HttpResponseMessage> CallAsync(string? token)
    {
        _ = hosts.MagicLinkServices; // Skips, or fails in CI, without a database.
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(OrdersApiAddress, "/orders"));
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        using var client = _api!.GetTestClient();
        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private async Task RegisterClientNamedAfterTheApiAsync()
    {
        await using var scope = hosts.MagicLinkServices.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
        if (await manager.FindByClientIdAsync(SignInHosts.OrdersApi, TestContext.Current.CancellationToken) is not null)
        {
            return;
        }

        await manager.CreateAsync(
            new OpenIddictApplicationDescriptor
            {
                ClientId = SignInHosts.OrdersApi,
                ClientType = ClientTypes.Public,
                RedirectUris = { SignInHosts.AppCallback },
                Permissions =
                {
                    Permissions.Endpoints.Authorization,
                    Permissions.Endpoints.Token,
                    Permissions.GrantTypes.AuthorizationCode,
                    Permissions.ResponseTypes.Code,
                },
                Requirements = { Requirements.Features.ProofKeyForCodeExchange },
            },
            TestContext.Current.CancellationToken);
    }

    private async Task<JsonDocument> SignInAsync(string clientId, string scope)
    {
        var browser = hosts.NewBrowser();
        var (authorize, verifier, _) = NewAuthorization(scope);
        var query = authorize.Query.Replace("client_id=" + SignInHosts.ClientId, "client_id=" + clientId, StringComparison.Ordinal);
        authorize = new Uri(SignInHosts.MagicLink, "/connect/authorize" + query);

        SignInMessage message;
        using (var emailForm = await SignInFlow.OpenEmailFormAsync(browser, authorize))
        {
            message = await hosts.StartAsync(browser, emailForm, SignInHosts.Person);
        }

        using var confirmed = await SignInFlow.TypeCodeAsync(browser, message.Code);
        var code = await CodeFrom(await SignInFlow.ContinueAsync(browser, confirmed, stopAtHost: SignInHosts.App.Host));

        using var response = await browser.SendAsync(new HttpRequestMessage(HttpMethod.Post, new Uri(SignInHosts.MagicLink, "/connect/token"))
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["grant_type"] = "authorization_code",
                ["client_id"] = clientId,
                ["code"] = code,
                ["redirect_uri"] = SignInHosts.AppCallback.ToString(),
                ["code_verifier"] = verifier,
            }),
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ReadJson(response);
    }
}
