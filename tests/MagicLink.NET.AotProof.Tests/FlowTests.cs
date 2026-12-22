using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;

namespace MagicLink.AotProof.Tests;

/// <summary>
/// The flows of MagicLink.NET hosted in the proof app, on the PostgreSQL store. A person signs in through MagicLink.NET's
/// sign-in page with the code from the email, as in any host.
/// </summary>
public sealed class FlowTests(ProofHost host) : IClassFixture<ProofHost>
{
    private const string RedirectUri = "http://localhost/callback";

    private HttpClient Client => host.Client;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Discovery_lists_the_endpoints_and_pkce()
    {
        using var document = await GetJson("/.well-known/openid-configuration");
        var root = document.RootElement;

        Assert.EndsWith("/connect/token", root.GetProperty("token_endpoint").GetString(), StringComparison.Ordinal);
        Assert.EndsWith("/connect/authorize", root.GetProperty("authorization_endpoint").GetString(), StringComparison.Ordinal);
        Assert.EndsWith("/.well-known/jwks", root.GetProperty("jwks_uri").GetString(), StringComparison.Ordinal);
        Assert.Contains("code", Strings(root.GetProperty("response_types_supported")), StringComparer.Ordinal);
        Assert.Contains("S256", Strings(root.GetProperty("code_challenge_methods_supported")), StringComparer.Ordinal);
    }

    [Fact]
    public async Task Discovery_lists_the_scope_of_the_registered_api()
    {
        using var document = await GetJson("/.well-known/openid-configuration");

        Assert.Contains(ProofClients.ApiScope, Strings(document.RootElement.GetProperty("scopes_supported")), StringComparer.Ordinal);
    }

    [Fact]
    public async Task Jwks_has_a_signing_key()
    {
        using var document = await GetJson("/.well-known/jwks");

        var key = Assert.Single(document.RootElement.GetProperty("keys").EnumerateArray());
        Assert.Equal("RSA", key.GetProperty("kty").GetString());
        Assert.Equal("sig", key.GetProperty("use").GetString());
    }

    [Fact]
    public async Task Code_flow_with_pkce_returns_tokens_that_open_api_me()
    {
        var verifier = NewVerifier();
        var code = await Authorize(ProofClients.PublicClientId, Challenge(verifier));

        using var tokens = await RedeemCode(code, verifier);

        Assert.Equal(HttpStatusCode.OK, tokens.StatusCode);
        using var body = await ReadJson(tokens);
        Assert.True(body.RootElement.TryGetProperty("refresh_token", out _));
        using var me = await CallApiMe(body.RootElement.GetProperty("access_token").GetString()!);
        Assert.Equal(ProofClients.TestPerson, me.RootElement.GetProperty("subject").GetString());
        Assert.Equal([ProofClients.TestGroup], me.RootElement.GetProperty("groups").EnumerateArray().Select(static group => group.GetString()), StringComparer.Ordinal);
    }

    [Fact]
    public async Task Refresh_grant_returns_a_new_access_token()
    {
        var verifier = NewVerifier();
        var code = await Authorize(ProofClients.PublicClientId, Challenge(verifier));
        using var first = await ReadJson(await RedeemCode(code, verifier));

        using var refreshed = await PostToken(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["grant_type"] = "refresh_token",
            ["client_id"] = ProofClients.PublicClientId,
            ["refresh_token"] = first.RootElement.GetProperty("refresh_token").GetString()!,
        });

        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
        using var body = await ReadJson(refreshed);
        Assert.NotEqual(first.RootElement.GetProperty("access_token").GetString(), body.RootElement.GetProperty("access_token").GetString(), StringComparer.Ordinal);
        using var me = await CallApiMe(body.RootElement.GetProperty("access_token").GetString()!);
        Assert.Equal(ProofClients.TestPerson, me.RootElement.GetProperty("subject").GetString());
    }

    [Fact]
    public async Task Device_flow_gives_a_cli_tokens_after_the_person_types_the_user_code()
    {
        using var deviceResponse = await PostDevice(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["client_id"] = ProofClients.PublicClientId,
            ["scope"] = "openid offline_access",
        });
        Assert.Equal(HttpStatusCode.OK, deviceResponse.StatusCode);
        using var device = await ReadJson(deviceResponse);
        var deviceCode = device.RootElement.GetProperty("device_code").GetString()!;
        using (var pending = await PostToken(DeviceCodeGrant(deviceCode)))
        {
            Assert.Equal("authorization_pending", await Error(pending));
        }

        // The person opens the verification page in a browser, signs in there, and types the user code the CLI shows.
        var browser = new ProofBrowser(Client);
        using var verifyForm = await SignInAsync(browser, "/connect/verify");
        Assert.Equal(HttpStatusCode.OK, verifyForm.StatusCode);
        using (var approved = await browser.SubmitFormAsync(verifyForm, ("user_code", device.RootElement.GetProperty("user_code").GetString()!)))
        {
            Assert.Equal(HttpStatusCode.Redirect, approved.StatusCode);
            using var done = await browser.NavigateAsync(ProofBrowser.PathOf(approved.Headers.Location!));
            Assert.Equal(HttpStatusCode.OK, done.StatusCode);
        }

        using var tokens = await PostToken(DeviceCodeGrant(deviceCode));

        Assert.Equal(HttpStatusCode.OK, tokens.StatusCode);
        using var body = await ReadJson(tokens);
        Assert.True(body.RootElement.TryGetProperty("refresh_token", out _));
        using var me = await CallApiMe(body.RootElement.GetProperty("access_token").GetString()!);
        Assert.Equal(ProofClients.TestPerson, me.RootElement.GetProperty("subject").GetString());
    }

    [Fact]
    public async Task Ciba_gives_a_confidential_client_tokens_after_the_person_approves_from_the_email()
    {
        var text = "Pay " + Guid.NewGuid().ToString("N");
        var sentBefore = (await ReadApprovalsAsync()).Count;
        using var started = await PostCiba("/connect/ciba", new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["client_id"] = ProofClients.CibaClientId,
            ["client_secret"] = ProofClients.CibaClientSecret,
            ["scope"] = "openid",
            ["login_hint"] = ProofClients.TestPerson,
            ["binding_message"] = text,
        });
        Assert.Equal(HttpStatusCode.OK, started.StatusCode);
        using var request = await ReadJson(started);
        var authReqId = request.RootElement.GetProperty("auth_req_id").GetString()!;

        // The person opens the link of the approval email, which only shows the page, and presses Approve.
        var link = await WaitForApprovalAsync(sentBefore, text);
        var browser = new ProofBrowser(Client);
        using (var page = await browser.NavigateAsync(ProofBrowser.PathOf(new Uri(link))))
        {
            Assert.Equal(HttpStatusCode.OK, page.StatusCode);
            using var decided = await browser.SubmitFormAsync(page, ("decision", "approve"));
            Assert.Equal(HttpStatusCode.OK, decided.StatusCode);
        }

        using var tokens = await PostCiba("/connect/token", new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["grant_type"] = "urn:openid:params:grant-type:ciba",
            ["client_id"] = ProofClients.CibaClientId,
            ["client_secret"] = ProofClients.CibaClientSecret,
            ["auth_req_id"] = authReqId,
        });

        Assert.Equal(HttpStatusCode.OK, tokens.StatusCode);
        using var body = await ReadJson(tokens);
        Assert.True(body.RootElement.TryGetProperty("id_token", out _));
        using var me = await CallApiMe(body.RootElement.GetProperty("access_token").GetString()!);
        Assert.Equal(ProofClients.TestPerson, me.RootElement.GetProperty("subject").GetString());
    }

    [Fact]
    public async Task A_signed_in_person_denies_a_request_on_the_page_of_open_requests()
    {
        var text = "Pay " + Guid.NewGuid().ToString("N");
        using var started = await PostCiba("/connect/ciba", new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["client_id"] = ProofClients.CibaClientId,
            ["client_secret"] = ProofClients.CibaClientSecret,
            ["scope"] = "openid",
            ["login_hint"] = ProofClients.TestPerson,
            ["binding_message"] = text,
        });
        Assert.Equal(HttpStatusCode.OK, started.StatusCode);
        using var request = await ReadJson(started);

        var browser = new ProofBrowser(Client);
        using (var page = await SignInAsync(browser, "/approvals"))
        {
            Assert.Equal(HttpStatusCode.OK, page.StatusCode);
            using var decided = await browser.SubmitFormOfAsync(page, text, ("decision", "deny"));
            Assert.Equal(HttpStatusCode.SeeOther, decided.StatusCode);
        }

        using var tokens = await PostCiba("/connect/token", new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["grant_type"] = "urn:openid:params:grant-type:ciba",
            ["client_id"] = ProofClients.CibaClientId,
            ["client_secret"] = ProofClients.CibaClientSecret,
            ["auth_req_id"] = request.RootElement.GetProperty("auth_req_id").GetString()!,
        });
        Assert.Equal("access_denied", await Error(tokens));
    }

    private async Task<HttpResponseMessage> PostCiba(string path, IEnumerable<KeyValuePair<string, string>> form)
    {
        using var content = new FormUrlEncodedContent(form);
        return await Client.PostAsync(path, content, Cancel);
    }

    /// <summary>The link of the approval email that asks for <paramref name="text"/>, after the <paramref name="sentBefore"/> emails before it.</summary>
    private async Task<string> WaitForApprovalAsync(int sentBefore, string text)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            var (count, link, message) = await ReadApprovalsAsync();
            if (count > sentBefore && string.Equals(message, text, StringComparison.Ordinal))
            {
                return link!;
            }

            await Task.Delay(50, Cancel);
        }

        throw new TimeoutException("No approval email arrived within 5 seconds.");
    }

    private async Task<(int Count, string? Link, string? Message)> ReadApprovalsAsync()
    {
        using var response = await Client.GetAsync("/proof/approvals?email=" + Uri.EscapeDataString(ProofClients.TestPerson), Cancel);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJson(response);
        var link = body.RootElement.GetProperty("link");
        var message = body.RootElement.GetProperty("bindingMessage");
        return (body.RootElement.GetProperty("count").GetInt32(), link.ValueKind == JsonValueKind.Null ? null : link.GetString(), message.ValueKind == JsonValueKind.Null ? null : message.GetString());
    }

    [Fact]
    public async Task Wrong_pkce_verifier_is_refused()
    {
        var code = await Authorize(ProofClients.PublicClientId, Challenge(NewVerifier()));

        using var response = await RedeemCode(code, NewVerifier());

        Assert.Equal("invalid_grant", await Error(response));
    }

    [Fact]
    public async Task Unknown_client_gets_no_code()
    {
        using var response = await Client.GetAsync(AuthorizeUri("unknown-client", Challenge(NewVerifier())), Cancel);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null(response.Headers.Location);
        Assert.Contains("ID2052", await response.Content.ReadAsStringAsync(Cancel), StringComparison.Ordinal); // invalid client_id
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not-a-token")]
    public async Task Api_me_without_a_valid_token_is_401(string? token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/me");
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        using var response = await Client.SendAsync(request, Cancel);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static string NewVerifier() => Base64Url(RandomNumberGenerator.GetBytes(32));

    private static string Challenge(string verifier) => Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));

    private static string Base64Url(byte[] bytes) => WebEncoders.Base64UrlEncode(bytes);

    private static string AuthorizeUri(string clientId, string challenge) => QueryHelpers.AddQueryString("/connect/authorize", new Dictionary<string, string?>(StringComparer.Ordinal)
    {
        ["client_id"] = clientId,
        ["response_type"] = "code",
        ["redirect_uri"] = RedirectUri,
        ["scope"] = "openid offline_access",
        ["code_challenge"] = challenge,
        ["code_challenge_method"] = "S256",
        ["state"] = "proof-state",
    });

    /// <summary>
    /// Asks for an authorization code in a fresh browser. MagicLink.NET sends it to its sign-in page; the person types
    /// their address and then the code from the email, and the browser goes back to the authorization endpoint, which
    /// redirects to the application with the code.
    /// </summary>
    private async Task<string> Authorize(string clientId, string challenge)
    {
        var browser = new ProofBrowser(Client);

        using var response = await SignInAsync(browser, AuthorizeUri(clientId, challenge));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location!;
        Assert.StartsWith(RedirectUri, location.ToString(), StringComparison.Ordinal);
        var query = QueryHelpers.ParseQuery(location.Query);
        Assert.Equal("proof-state", query["state"].ToString());
        return query["code"].ToString();
    }

    /// <summary>
    /// Opens <paramref name="path"/> in <paramref name="browser"/>, which MagicLink.NET sends to its sign-in page; the
    /// person types their address and then the code from the email, and the browser goes back to where it started.
    /// Returns that last answer.
    /// </summary>
    private async Task<HttpResponseMessage> SignInAsync(ProofBrowser browser, string path)
    {
        using var emailForm = await browser.NavigateAsync(path);
        Assert.Equal(HttpStatusCode.OK, emailForm.StatusCode);
        var sentBefore = (await ReadMailboxAsync()).Count;
        using (var sent = await browser.SubmitFormAsync(emailForm, ("email", ProofClients.TestPerson)))
        {
            Assert.Equal(HttpStatusCode.SeeOther, sent.StatusCode);
        }

        var mailCode = await WaitForMailAsync(sentBefore);
        using var codeForm = await browser.NavigateAsync("/signin/code");
        Assert.Equal(HttpStatusCode.OK, codeForm.StatusCode);
        using var confirmed = await browser.SubmitFormAsync(codeForm, ("code", mailCode));
        Assert.Equal(HttpStatusCode.Redirect, confirmed.StatusCode);

        return await browser.NavigateAsync(ProofBrowser.PathOf(confirmed.Headers.Location!));
    }

    /// <summary>The code of the sign-in email after the <paramref name="sentBefore"/> emails before it, which go out in the background.</summary>
    private async Task<string> WaitForMailAsync(int sentBefore)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            var mailbox = await ReadMailboxAsync();
            if (mailbox.Count > sentBefore)
            {
                return mailbox.Code!;
            }

            await Task.Delay(50, Cancel);
        }

        throw new TimeoutException("No sign-in email arrived within 5 seconds.");
    }

    private async Task<(int Count, string? Code)> ReadMailboxAsync()
    {
        using var response = await Client.GetAsync("/proof/mailbox?email=" + Uri.EscapeDataString(ProofClients.TestPerson), Cancel);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJson(response);
        var code = body.RootElement.GetProperty("code");
        return (body.RootElement.GetProperty("count").GetInt32(), code.ValueKind == JsonValueKind.Null ? null : code.GetString());
    }

    private Task<HttpResponseMessage> RedeemCode(string code, string verifier) => PostToken(new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["grant_type"] = "authorization_code",
        ["client_id"] = ProofClients.PublicClientId,
        ["code"] = code,
        ["code_verifier"] = verifier,
        ["redirect_uri"] = RedirectUri,
    });

    private static Dictionary<string, string> DeviceCodeGrant(string deviceCode) => new(StringComparer.Ordinal)
    {
        ["grant_type"] = "urn:ietf:params:oauth:grant-type:device_code",
        ["client_id"] = ProofClients.PublicClientId,
        ["device_code"] = deviceCode,
    };

    private async Task<HttpResponseMessage> PostDevice(IEnumerable<KeyValuePair<string, string>> form)
    {
        using var content = new FormUrlEncodedContent(form);
        return await Client.PostAsync("/connect/device", content, Cancel);
    }

    private async Task<HttpResponseMessage> PostToken(IEnumerable<KeyValuePair<string, string>> form)
    {
        using var content = new FormUrlEncodedContent(form);
        return await Client.PostAsync("/connect/token", content, Cancel);
    }

    private async Task<JsonDocument> CallApiMe(string accessToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await Client.SendAsync(request, Cancel);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ReadJson(response);
    }

    private async Task<JsonDocument> GetJson(string path)
    {
        using var response = await Client.GetAsync(path, Cancel);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ReadJson(response);
    }

    private static async Task<string?> Error(HttpResponseMessage response)
    {
        Assert.False(response.IsSuccessStatusCode);
        using var body = await ReadJson(response);
        return body.RootElement.GetProperty("error").GetString();
    }

    private static async Task<JsonDocument> ReadJson(HttpResponseMessage response)
        => JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancel));

    private static List<string> Strings(JsonElement array) => array.EnumerateArray().Select(item => item.GetString() ?? string.Empty).ToList();
}
