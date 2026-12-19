using System.Net;
using System.Text.Json;
using static MagicLink.Tests.SignIn.Oidc;

namespace MagicLink.Tests.SignIn;

// docs/specs/magiclink-net-issue-access-tokens-with-an-audience-for-an-api.md, criteria 1 to 4: an access token carries in
// aud the audiences of the API scopes it is issued for, on sign-in, refresh and the device flow (issue #139).
public sealed class ApiAudienceTests(SignInHosts hosts) : IClassFixture<SignInHosts>
{
    private static readonly Uri Verify = new(SignInHosts.MagicLink, "/connect/verify");

    [Fact]
    public async Task Sign_in_with_an_api_scope_puts_the_audience_in_aud()
    {
        using var tokens = await SignInAsync("openid orders-api");

        using var accessToken = AccessToken(tokens);
        Assert.Equal(["orders-api"], Audiences(accessToken));
        Assert.Equal(SignInHosts.PersonGroups, Strings(accessToken.RootElement.GetProperty("groups")));
    }

    [Fact]
    public async Task Sign_in_without_an_api_scope_gives_a_token_without_aud()
    {
        using var tokens = await SignInAsync("openid email");

        using var accessToken = AccessToken(tokens);
        Assert.False(accessToken.RootElement.TryGetProperty("aud", out _));
    }

    [Fact]
    public async Task Either_scope_of_an_api_gives_its_audience_and_the_scopes_are_in_the_scope_claim()
    {
        using var tokens = await SignInAsync("openid ledger.read ledger.write");

        using var accessToken = AccessToken(tokens);
        Assert.Equal(["ledger-api"], Audiences(accessToken));
        Assert.Equal(["ledger.read", "ledger.write", "openid"], ScopeClaim(accessToken).Order(StringComparer.Ordinal), StringComparer.Ordinal);

        using var one = await SignInAsync("openid ledger.write");
        using var oneToken = AccessToken(one);
        Assert.Equal(["ledger-api"], Audiences(oneToken));
        Assert.Equal(["ledger.write", "openid"], ScopeClaim(oneToken).Order(StringComparer.Ordinal), StringComparer.Ordinal);
    }

    [Fact]
    public async Task Scopes_of_two_apis_give_both_audiences()
    {
        using var tokens = await SignInAsync("openid orders-api ledger.read");

        using var accessToken = AccessToken(tokens);
        Assert.Equal(["ledger-api", "orders-api"], Audiences(accessToken).Order(StringComparer.Ordinal), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_refresh_without_a_scope_parameter_keeps_the_audience()
    {
        using var tokens = await SignInAsync("openid orders-api offline_access");

        using var response = await PostRefreshAsync(hosts.NewBrowser(), RefreshToken(tokens));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var refreshed = await ReadJson(response);
        using var accessToken = AccessToken(refreshed);
        Assert.Equal(["orders-api"], Audiences(accessToken));
        Assert.Equal(SignInHosts.PersonGroups, Strings(accessToken.RootElement.GetProperty("groups")));
    }

    [Fact]
    public async Task A_refresh_that_asks_for_no_api_scope_gives_a_token_without_aud()
    {
        using var tokens = await SignInAsync("openid orders-api offline_access");

        using var response = await PostRefreshAsync(hosts.NewBrowser(), RefreshToken(tokens), "openid");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var refreshed = await ReadJson(response);
        using var accessToken = AccessToken(refreshed);
        Assert.False(accessToken.RootElement.TryGetProperty("aud", out _));
    }

    [Fact]
    public async Task A_refresh_after_a_narrowed_one_works_the_audience_out_from_the_scopes_asked()
    {
        using var tokens = await SignInAsync("openid orders-api ledger.read offline_access");

        using var response = await PostRefreshAsync(hosts.NewBrowser(), RefreshToken(tokens), "openid ledger.read");

        using var refreshed = await ReadJson(response);
        using var accessToken = AccessToken(refreshed);
        Assert.Equal(["ledger-api"], Audiences(accessToken));
    }

    [Fact]
    public async Task A_refresh_after_a_scope_moved_to_another_api_leaves_out_the_scope_and_the_audience()
    {
        using var tokens = await SignInAsync("openid orders-api ledger.read offline_access");

        using var moved = hosts.MoveScope(SignInHosts.LedgerRead, "billing-api");
        using var response = await PostRefreshAsync(hosts.NewBrowser(), RefreshToken(tokens));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var refreshed = await ReadJson(response);
        using var accessToken = AccessToken(refreshed);
        Assert.Equal(["orders-api"], Audiences(accessToken));
        Assert.DoesNotContain("ledger.read", ScopeClaim(accessToken), StringComparer.Ordinal);
        Assert.Contains("orders-api", ScopeClaim(accessToken), StringComparer.Ordinal);
        Assert.DoesNotContain("ledger.read", refreshed.RootElement.GetProperty("scope").GetString()!.Split(' '), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_refresh_after_a_narrowed_one_and_a_move_out_of_the_grant_keeps_the_scope_that_did_not_move()
    {
        using var tokens = await SignInAsync("openid orders-api ledger.read offline_access");

        // The narrowed refresh rolls a refresh token whose resources are only ledger-api; the grant's audiences, orders-api
        // and ledger-api, must still come from the carried claim.
        using var narrowed = await PostRefreshAsync(hosts.NewBrowser(), RefreshToken(tokens), "openid ledger.read offline_access");
        using var narrowedTokens = await ReadJson(narrowed);

        // billing-api is outside the grant, so ledger.read goes, while orders-api did not move and stays.
        using var moved = hosts.MoveScope(SignInHosts.LedgerRead, "billing-api");
        using var after = await PostRefreshAsync(hosts.NewBrowser(), RefreshToken(narrowedTokens));
        Assert.Equal(HttpStatusCode.OK, after.StatusCode);
        using var afterTokens = await ReadJson(after);
        using var afterToken = AccessToken(afterTokens);
        Assert.Equal(["orders-api"], Audiences(afterToken));
        Assert.Contains("orders-api", ScopeClaim(afterToken), StringComparer.Ordinal);
        Assert.DoesNotContain("ledger.read", ScopeClaim(afterToken), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_refresh_of_a_grant_with_no_api_audience_does_not_gain_one_when_an_api_takes_a_scope_of_it()
    {
        using var tokens = await SignInAsync("openid email offline_access");

        using var assigned = hosts.AssignScope("email", SignInHosts.OrdersApi);
        using var response = await PostRefreshAsync(hosts.NewBrowser(), RefreshToken(tokens));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var refreshed = await ReadJson(response);
        using var accessToken = AccessToken(refreshed);
        Assert.False(accessToken.RootElement.TryGetProperty("aud", out _));
        Assert.DoesNotContain("email", ScopeClaim(accessToken), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_narrowed_refresh_that_asks_for_a_moved_scope_keeps_the_rest_of_the_grant()
    {
        using var tokens = await SignInAsync("openid orders-api ledger.read offline_access");

        using var moved = hosts.MoveScope(SignInHosts.LedgerRead, "billing-api");
        using var narrowed = await PostRefreshAsync(hosts.NewBrowser(), RefreshToken(tokens), "openid ledger.read");
        Assert.Equal(HttpStatusCode.OK, narrowed.StatusCode);
        using var narrowedTokens = await ReadJson(narrowed);
        using (var accessToken = AccessToken(narrowedTokens))
        {
            Assert.False(accessToken.RootElement.TryGetProperty("aud", out _));
            Assert.DoesNotContain("ledger.read", ScopeClaim(accessToken), StringComparer.Ordinal);
        }

        using var next = await PostRefreshAsync(hosts.NewBrowser(), RefreshToken(narrowedTokens));
        Assert.Equal(HttpStatusCode.OK, next.StatusCode);
        using var nextTokens = await ReadJson(next);
        using var nextToken = AccessToken(nextTokens);
        Assert.Equal(["orders-api"], Audiences(nextToken));
    }

    [Fact]
    public async Task A_device_code_keeps_the_audience_of_a_scope_that_did_not_move_when_another_moved()
    {
        using var response = await DeviceResponseAsync("orders-api ledger.write", movedAfterApproval: true, moving: SignInHosts.LedgerWrite);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var tokens = await ReadJson(response);
        using var accessToken = AccessToken(tokens);
        Assert.Equal(["orders-api"], Audiences(accessToken));
        Assert.DoesNotContain("ledger.write", ScopeClaim(accessToken), StringComparer.Ordinal);
        Assert.DoesNotContain("ledger.write", tokens.RootElement.GetProperty("scope").GetString()!.Split(' '), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_refresh_after_a_scope_moved_to_another_api_of_the_grant_leaves_out_the_moved_scope()
    {
        using var tokens = await SignInAsync("openid orders-api ledger.read offline_access");

        // orders-api is in the grant through its own scope, but ledger.read was authorized for ledger-api, not for it.
        using var moved = hosts.MoveScope(SignInHosts.LedgerRead, SignInHosts.OrdersApi);
        using var response = await PostRefreshAsync(hosts.NewBrowser(), RefreshToken(tokens));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var refreshed = await ReadJson(response);
        using var accessToken = AccessToken(refreshed);
        Assert.Equal(["orders-api"], Audiences(accessToken));
        Assert.Contains("orders-api", ScopeClaim(accessToken), StringComparer.Ordinal);
        Assert.DoesNotContain("ledger.read", ScopeClaim(accessToken), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_device_code_whose_scope_moved_to_another_api_of_the_grant_leaves_out_the_moved_scope()
    {
        using var response = await DeviceResponseAsync("orders-api ledger.write", movedAfterApproval: true, moving: SignInHosts.LedgerWrite, to: SignInHosts.OrdersApi);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var tokens = await ReadJson(response);
        using var accessToken = AccessToken(tokens);
        Assert.Equal(["orders-api"], Audiences(accessToken));
        Assert.Contains("orders-api", ScopeClaim(accessToken), StringComparer.Ordinal);
        Assert.DoesNotContain("ledger.write", ScopeClaim(accessToken), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_refresh_whose_every_scope_moved_is_refused_with_invalid_grant()
    {
        using var tokens = await SignInAsync("ledger.read offline_access");

        using var moved = hosts.MoveScope(SignInHosts.LedgerRead, "billing-api");
        using var response = await PostRefreshAsync(hosts.NewBrowser(), RefreshToken(tokens), "ledger.read");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("invalid_grant", await ErrorOf(response));
    }

    [Fact]
    public async Task A_device_code_approved_before_a_scope_moved_gives_a_token_without_the_moved_scope()
    {
        using var response = await DeviceResponseAsync("email orders-api", movedAfterApproval: true);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var tokens = await ReadJson(response);
        using var accessToken = AccessToken(tokens);
        Assert.False(accessToken.RootElement.TryGetProperty("aud", out _));
        Assert.DoesNotContain("orders-api", ScopeClaim(accessToken), StringComparer.Ordinal);
        Assert.DoesNotContain("orders-api", tokens.RootElement.GetProperty("scope").GetString()!.Split(' '), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_device_code_whose_every_scope_moved_is_refused_with_invalid_grant()
    {
        using var response = await DeviceResponseAsync("orders-api", movedAfterApproval: true);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("invalid_grant", await ErrorOf(response));
    }

    [Fact]
    public async Task The_device_flow_puts_the_audience_in_aud()
    {
        using var tokens = await DeviceTokensAsync("openid orders-api");

        using var accessToken = AccessToken(tokens);
        Assert.Equal(["orders-api"], Audiences(accessToken));
    }

    [Fact]
    public async Task The_device_flow_without_an_api_scope_gives_a_token_without_aud()
    {
        using var tokens = await DeviceTokensAsync("openid email");

        using var accessToken = AccessToken(tokens);
        Assert.False(accessToken.RootElement.TryGetProperty("aud", out _));
    }

    [Fact]
    public async Task A_client_that_is_not_allowed_an_api_scope_is_refused_with_invalid_scope()
    {
        using var response = await hosts.NewBrowser().SendAsync(new HttpRequestMessage(HttpMethod.Post, new Uri(SignInHosts.MagicLink, "/connect/device"))
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["client_id"] = SignInHosts.CliClientId,
                ["scope"] = "openid ledger.read",
            }),
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("invalid_scope", await ErrorOf(response));
    }

    [Fact]
    public async Task A_client_that_is_not_allowed_an_api_scope_is_refused_with_invalid_scope_on_sign_in()
    {
        var (authorize, _, _) = NewAuthorization("openid orders-api");
        var query = authorize.Query.Replace("client_id=" + SignInHosts.ClientId, "client_id=" + SignInHosts.NarrowClientId, StringComparison.Ordinal);

        using var response = await hosts.NewBrowser().NavigateAsync(new Uri(SignInHosts.MagicLink, "/connect/authorize" + query));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("invalid_scope", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    private static string RefreshToken(JsonDocument tokens) => tokens.RootElement.GetProperty("refresh_token").GetString()!;

    private static JsonDocument AccessToken(JsonDocument tokens) => Payload(tokens.RootElement.GetProperty("access_token").GetString()!);

    private static string[] Audiences(JsonDocument token)
    {
        var aud = token.RootElement.GetProperty("aud");
        return aud.ValueKind == JsonValueKind.String ? [aud.GetString()!] : Strings(aud);
    }

    private static string[] ScopeClaim(JsonDocument token)
    {
        var scope = token.RootElement.GetProperty("scope");
        return scope.ValueKind == JsonValueKind.String ? scope.GetString()!.Split(' ') : Strings(scope);
    }

    private async Task<JsonDocument> SignInAsync(string scope)
    {
        var browser = hosts.NewBrowser();
        var (authorize, verifier, _) = NewAuthorization(scope);
        SignInMessage message;
        using (var emailForm = await SignInFlow.OpenEmailFormAsync(browser, authorize))
        {
            message = await hosts.StartAsync(browser, emailForm, SignInHosts.Person);
        }

        using var confirmed = await SignInFlow.TypeCodeAsync(browser, message.Code);
        var code = await CodeFrom(await SignInFlow.ContinueAsync(browser, confirmed, stopAtHost: SignInHosts.App.Host));
        return await RedeemAsync(browser, code, verifier);
    }

    private async Task<JsonDocument> DeviceTokensAsync(string scope)
    {
        using var response = await DeviceResponseAsync(scope, movedAfterApproval: false);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ReadJson(response);
    }

    // The person approves the device, then the scope may move, then the device collects its tokens.
    private async Task<HttpResponseMessage> DeviceResponseAsync(string scope, bool movedAfterApproval, string moving = SignInHosts.OrdersApi, string to = "billing-api")
    {
        var cli = hosts.NewBrowser();
        using var device = await RequestDeviceCodeAsync(cli, scope);
        var browser = hosts.NewBrowser();
        using (var form = await hosts.SignInAsync(browser, Verify))
        {
            var verification = await HtmlForm.ReadAsync(form);
            using var answer = await verification.SubmitAsync(browser, ("user_code", device.RootElement.GetProperty("user_code").GetString()!));
            if (answer.StatusCode == HttpStatusCode.Redirect)
            {
                using var done = await browser.NavigateAsync(new Uri(SignInHosts.MagicLink, answer.Headers.Location!));
                Assert.Equal(HttpStatusCode.OK, done.StatusCode);
            }
        }

        using var moved = movedAfterApproval ? hosts.MoveScope(moving, to) : null;
        return await PostDeviceCodeAsync(cli, device.RootElement.GetProperty("device_code").GetString()!);
    }
}
