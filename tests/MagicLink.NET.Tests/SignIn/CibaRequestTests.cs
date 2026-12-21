using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenIddict.Abstractions;

namespace MagicLink.Tests.SignIn;

// docs/specs/magiclink-net-approve-an-action-through-ciba.md, criteria 1, 5, 6 and 7 (issue #145).
public sealed class CibaRequestTests(SignInHosts hosts) : IClassFixture<SignInHosts>
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_confidential_client_gets_an_auth_req_id_and_the_request_is_stored()
    {
        using var response = await PostAsync(Form());
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await Oidc.ReadJson(response);
        var id = body.RootElement.GetProperty("auth_req_id").GetString();
        Assert.True(id!.Length >= 22); // 128 bits in base64url
        Assert.Equal(600, body.RootElement.GetProperty("expires_in").GetInt32());
        Assert.Equal(5, body.RootElement.GetProperty("interval").GetInt32());

        await using var scope = hosts.MagicLinkServices.CreateAsyncScope();
        var tokens = scope.ServiceProvider.GetRequiredService<IOpenIddictTokenManager>();
        Assert.Null(await tokens.FindByReferenceIdAsync(id, Cancel)); // only the hash is stored
        var stored = await tokens.FindByReferenceIdAsync(CibaEndpoint.Hash(id), Cancel);
        Assert.NotNull(stored);
        Assert.Equal(SignInHosts.NormalizedPerson, await tokens.GetSubjectAsync(stored, Cancel));
        Assert.Equal(CibaEndpoint.TokenType, await tokens.GetTypeAsync(stored, Cancel));
        Assert.Equal(CibaEndpoint.PendingStatus, await tokens.GetStatusAsync(stored, Cancel));
        var applications = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
        var client = await applications.FindByClientIdAsync(SignInHosts.CibaClientId, Cancel);
        Assert.Equal(await applications.GetIdAsync(client!, Cancel), await tokens.GetApplicationIdAsync(stored, Cancel));
        Assert.InRange((await tokens.GetExpirationDateAsync(stored, Cancel))!.Value, hosts.Clock.GetUtcNow().AddSeconds(590), hosts.Clock.GetUtcNow().AddSeconds(601));
        var properties = await tokens.GetPropertiesAsync(stored, Cancel);
        Assert.Equal("Transfer 10 euro", properties[CibaEndpoint.BindingMessageProperty].GetString());
        Assert.Equal("openid", properties[CibaEndpoint.ScopesProperty].GetString());
    }

    [Theory]
    [InlineData("openid offline_access")]
    [InlineData("openid email")]
    [InlineData("openid no-such-scope")]
    public async Task A_scope_the_client_may_not_have_gets_invalid_scope(string scope)
    {
        var form = Form();
        form["scope"] = scope;
        using var response = await PostAsync(form);
        Assert.Equal("invalid_scope", await Oidc.ErrorOf(response));
    }

    [Fact]
    public async Task The_client_may_authenticate_with_basic_auth()
    {
        var form = Form();
        form.Remove("client_id");
        form.Remove("client_secret");
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(SignInHosts.MagicLink, "/connect/ciba")) { Content = new FormUrlEncodedContent(form) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(SignInHosts.CibaClientId + ":" + SignInHosts.CibaSecret)));
        using var response = await hosts.NewBrowser().SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData(null, 600)]
    [InlineData("120", 120)]
    [InlineData("3600", 600)]
    [InlineData("0120", 120)]
    [InlineData("99999999999999999999", 600)]
    public async Task The_requested_expiry_is_honoured_up_to_the_default(string? requested, int expected)
    {
        var form = Form();
        if (requested is not null)
        {
            form["requested_expiry"] = requested;
        }

        using var response = await PostAsync(form);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await Oidc.ReadJson(response);
        Assert.Equal(expected, body.RootElement.GetProperty("expires_in").GetInt32());
    }

    [Fact]
    public async Task A_client_without_the_permission_gets_unauthorized_client()
    {
        var form = Form();
        form["client_id"] = SignInHosts.NoCibaClientId;
        using var response = await PostAsync(form);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("unauthorized_client", await Oidc.ErrorOf(response));
    }

    [Fact]
    public async Task A_public_client_gets_invalid_client()
    {
        var form = Form();
        form["client_id"] = SignInHosts.PublicCibaClientId;
        using var response = await PostAsync(form);
        Assert.Equal("invalid_client", await Oidc.ErrorOf(response));
    }

    [Theory]
    [InlineData("wrong")]
    [InlineData(null)]
    public async Task A_wrong_or_missing_secret_gets_invalid_client(string? secret)
    {
        var form = Form();
        if (secret is null)
        {
            form.Remove("client_secret");
        }
        else
        {
            form["client_secret"] = secret;
        }

        using var response = await PostAsync(form);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("invalid_client", await Oidc.ErrorOf(response));
    }

    [Theory]
    [InlineData(SignInHosts.UnlistedPerson, false)]
    [InlineData(SignInHosts.LeavesLaterPerson, true)]
    public async Task An_address_the_source_refuses_gets_unknown_user_id_and_nothing_is_stored(string address, bool removeFirst)
    {
        if (removeFirst)
        {
            await hosts.RemoveFromFileAsync(address);
        }

        var form = Form();
        form["login_hint"] = address;
        form["binding_message"] = "refused-" + Guid.NewGuid().ToString("N");
        var logged = hosts.Logs.Entries.Count(static e => e.Message.Contains("CIBA request named a person", StringComparison.Ordinal));

        using var response = await PostAsync(form);

        Assert.Equal("unknown_user_id", await Oidc.ErrorOf(response));
        Assert.Equal(logged + 1, hosts.Logs.Entries.Count(static e => e.Message.Contains("CIBA request named a person", StringComparison.Ordinal)));
        Assert.DoesNotContain(hosts.Logs.Entries, entry => entry.Message.Contains(address, StringComparison.OrdinalIgnoreCase));
        await using var scope = hosts.MagicLinkServices.CreateAsyncScope();
        var tokens = scope.ServiceProvider.GetRequiredService<IOpenIddictTokenManager>();
        await foreach (var token in tokens.FindBySubjectAsync(address, Cancel))
        {
            Assert.Fail("A request was stored for a refused address.");
        }
    }

    [Theory]
    [InlineData("binding_message", null)]
    [InlineData("login_hint", null)]
    [InlineData("scope", "email")]
    [InlineData("login_hint_token", "x")]
    [InlineData("id_token_hint", "x")]
    [InlineData("client_notification_token", "x")]
    [InlineData("request", "x")]
    [InlineData("request_uri", "https://x.test/r")]
    public async Task A_request_that_does_not_fit_poll_mode_gets_invalid_request(string name, string? value)
    {
        var form = Form();
        if (value is null)
        {
            form.Remove(name);
        }
        else
        {
            form[name] = value;
        }

        using var response = await PostAsync(form);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("invalid_request", await Oidc.ErrorOf(response));
    }

    [Fact]
    public async Task A_repeated_parameter_gets_invalid_request()
    {
        var pairs = Form().Select(static p => p).Append(new("binding_message", "second")).ToList();
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(SignInHosts.MagicLink, "/connect/ciba")) { Content = new FormUrlEncodedContent(pairs) };
        using var response = await hosts.NewBrowser().SendAsync(request);
        Assert.Equal("invalid_request", await Oidc.ErrorOf(response));
    }

    [Fact]
    public async Task Basic_credentials_together_with_a_body_secret_get_invalid_request()
    {
        var form = Form();
        form.Remove("client_id");
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(SignInHosts.MagicLink, "/connect/ciba")) { Content = new FormUrlEncodedContent(form) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(SignInHosts.CibaClientId + ":" + SignInHosts.CibaSecret)));
        using var response = await hosts.NewBrowser().SendAsync(request);
        Assert.Equal("invalid_request", await Oidc.ErrorOf(response));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-5")]
    [InlineData("12s")]
    public async Task A_requested_expiry_that_is_not_a_positive_number_gets_invalid_request(string requested)
    {
        var form = Form();
        form["requested_expiry"] = requested;
        using var response = await PostAsync(form);
        Assert.Equal("invalid_request", await Oidc.ErrorOf(response));
    }

    [Fact]
    public async Task A_form_beyond_the_form_limits_gets_invalid_request()
    {
        // FormOptions allows 1024 keys by default; reading more throws, which must not become a 500.
        var pairs = Form().Select(static p => p).Concat(Enumerable.Range(0, 1100).Select(static i => new KeyValuePair<string, string>("extra" + i, "x"))).ToList();
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(SignInHosts.MagicLink, "/connect/ciba")) { Content = new FormUrlEncodedContent(pairs) };
        using var response = await hosts.NewBrowser().SendAsync(request);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("invalid_request", await Oidc.ErrorOf(response));
    }

    [Fact]
    public async Task A_request_over_plain_http_gets_invalid_request()
    {
        var plain = new UriBuilder(SignInHosts.MagicLink) { Scheme = Uri.UriSchemeHttp, Port = -1, Path = "/connect/ciba" }.Uri;
        using var request = new HttpRequestMessage(HttpMethod.Post, plain) { Content = new FormUrlEncodedContent(Form()) };
        using var response = await hosts.NewBrowser().SendAsync(request);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("invalid_request", await Oidc.ErrorOf(response));
    }

    [Fact]
    public async Task A_request_that_is_not_form_urlencoded_gets_invalid_request()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(SignInHosts.MagicLink, "/connect/ciba")) { Content = new StringContent("{}", Encoding.UTF8, "application/json") };
        using var response = await hosts.NewBrowser().SendAsync(request);
        Assert.Equal("invalid_request", await Oidc.ErrorOf(response));
    }

    [Fact]
    public async Task Discovery_lists_the_endpoint_the_poll_mode_and_the_grant_type()
    {
        using var response = await hosts.NewBrowser().SendAsync(new HttpRequestMessage(HttpMethod.Get, new Uri(SignInHosts.MagicLink, "/.well-known/openid-configuration")));
        using var document = await Oidc.ReadJson(response);
        var root = document.RootElement;
        Assert.Equal("https://magiclink.test/connect/ciba", root.GetProperty("backchannel_authentication_endpoint").GetString());
        Assert.Equal(["poll"], Oidc.Strings(root.GetProperty("backchannel_token_delivery_modes_supported")));
        Assert.Contains(MagicLinkCiba.GrantType, Oidc.Strings(root.GetProperty("grant_types_supported")), StringComparer.Ordinal);
    }

    private static Dictionary<string, string> Form() => new(StringComparer.Ordinal)
    {
        ["client_id"] = SignInHosts.CibaClientId,
        ["client_secret"] = SignInHosts.CibaSecret,
        ["scope"] = "openid",
        ["login_hint"] = SignInHosts.Person,
        ["binding_message"] = "Transfer 10 euro",
    };

    private async Task<HttpResponseMessage> PostAsync(Dictionary<string, string> form) =>
        await hosts.NewBrowser().SendAsync(new HttpRequestMessage(HttpMethod.Post, new Uri(SignInHosts.MagicLink, "/connect/ciba"))
        {
            Content = new FormUrlEncodedContent(form),
        });
}
