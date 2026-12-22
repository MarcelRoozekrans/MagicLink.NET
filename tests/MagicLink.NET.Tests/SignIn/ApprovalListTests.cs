using System.Net;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using OpenIddict.Abstractions;
using static MagicLink.Tests.SignIn.Oidc;

namespace MagicLink.Tests.SignIn;

// docs/specs/magiclink-net-see-and-decide-open-approval-requests.md, criteria 1 to 5 (issue #149).
public sealed partial class ApprovalListTests(SignInHosts hosts) : IClassFixture<SignInHosts>
{
    private static readonly Uri Page = new(SignInHosts.MagicLink, "/approvals");

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_person_sees_only_their_own_open_requests_with_client_message_and_minutes_left()
    {
        var mine = await StartAsync(SignInHosts.Person);
        var theirs = await StartAsync(SignInHosts.OneGroupPerson);

        var browser = await SignedInAsync();
        hosts.Clock.Advance(TimeSpan.FromSeconds(90));
        var html = await ListAsync(browser);

        var item = Item(html, mine.Message.BindingMessage);
        Assert.Contains(SignInHosts.CibaClientId + " asks you to approve this", item, StringComparison.Ordinal);
        Assert.Contains("9 minutes left.", item, StringComparison.Ordinal);
        Assert.DoesNotContain(theirs.Message.BindingMessage, html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_client_with_a_display_name_is_listed_by_it()
    {
        await using (var scope = hosts.MagicLinkServices.CreateAsyncScope())
        {
            var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
            await manager.CreateAsync(new OpenIddictApplicationDescriptor
            {
                ClientId = "named-list-ciba",
                ClientSecret = SignInHosts.CibaSecret,
                ClientType = OpenIddictConstants.ClientTypes.Confidential,
                DisplayName = "Bank App",
                Permissions = { OpenIddictConstants.Permissions.Endpoints.Token, MagicLinkCiba.Permission },
            }, Cancel);
        }

        var (_, message) = await StartAsync(SignInHosts.Person, clientId: "named-list-ciba");
        var item = Item(await ListAsync(await SignedInAsync()), message.BindingMessage);

        Assert.Contains("Bank App asks you to approve this", item, StringComparison.Ordinal);
        Assert.DoesNotContain("named-list-ciba", item, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("approve", "approved")]
    [InlineData("deny", "denied")]
    public async Task A_decision_counts_as_on_the_email_page_and_takes_the_request_off_the_list(string decision, string status)
    {
        var (authReqId, message) = await StartAsync(SignInHosts.Person);
        var browser = await SignedInAsync();
        var form = Form(await ListAsync(browser), message.BindingMessage);

        using var decided = await PostAsync(browser, form, ("decision", decision));
        Assert.Equal(HttpStatusCode.SeeOther, decided.StatusCode);
        Assert.Equal("/approvals", decided.Headers.Location!.OriginalString);
        Assert.Equal(status, await StatusAsync(message));
        Assert.DoesNotContain(message.BindingMessage, await ListAsync(browser), StringComparison.Ordinal);

        using var link = await hosts.NewBrowser().NavigateAsync(message.Link);
        Assert.Equal(HttpStatusCode.Gone, link.StatusCode);
        Assert.Contains("already decided", await link.Content.ReadAsStringAsync(Cancel), StringComparison.Ordinal);

        using var tokens = await RedeemAsync(authReqId);
        if (string.Equals(decision, "approve", StringComparison.Ordinal))
        {
            using var body = await ReadJson(tokens);
            Assert.True(body.RootElement.TryGetProperty("access_token", out _));
        }
        else
        {
            Assert.Equal("access_denied", await ErrorOf(tokens));
        }
    }

    [Fact]
    public async Task A_post_for_another_persons_request_or_an_unknown_one_changes_nothing()
    {
        var mine = await StartAsync(SignInHosts.Person);
        var theirs = await StartAsync(SignInHosts.OneGroupPerson);
        var browser = await SignedInAsync();
        var form = Form(await ListAsync(browser), mine.Message.BindingMessage);

        foreach (var id in new[] { theirs.Message.RequestId, "not-an-id", Guid.NewGuid().ToString(), string.Empty })
        {
            using var response = await PostAsync(browser, form with { Request = id }, ("decision", "approve"));
            Assert.Equal(HttpStatusCode.Gone, response.StatusCode);
        }

        Assert.Equal(CibaEndpoint.PendingStatus, await StatusAsync(theirs.Message));
        Assert.Equal(CibaEndpoint.PendingStatus, await StatusAsync(mine.Message));
    }

    [Fact]
    public async Task A_decided_request_is_not_listed_and_a_post_for_it_changes_nothing()
    {
        var (_, message) = await StartAsync(SignInHosts.Person);
        var browser = await SignedInAsync();
        var form = Form(await ListAsync(browser), message.BindingMessage);

        // Decided on the email page while the list was open.
        var emailBrowser = hosts.NewBrowser();
        using var page = await emailBrowser.NavigateAsync(message.Link);
        using var denied = await (await HtmlForm.ReadAsync(page)).SubmitAsync(emailBrowser, ("decision", "deny"));
        Assert.Equal(HttpStatusCode.OK, denied.StatusCode);

        using var response = await PostAsync(browser, form, ("decision", "approve"));
        Assert.Equal(HttpStatusCode.Gone, response.StatusCode);
        Assert.Equal("denied", await StatusAsync(message));
        Assert.DoesNotContain(message.BindingMessage, await ListAsync(browser), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_expired_request_is_not_listed_a_post_for_it_changes_nothing_and_the_empty_list_says_so()
    {
        var (_, message) = await StartAsync(SignInHosts.Person);
        var browser = await SignedInAsync();
        var form = Form(await ListAsync(browser), message.BindingMessage);

        hosts.Clock.Advance(TimeSpan.FromSeconds(601));

        using var response = await PostAsync(browser, form, ("decision", "approve"));
        Assert.Equal(HttpStatusCode.Gone, response.StatusCode);
        Assert.Equal(CibaEndpoint.PendingStatus, await StatusAsync(message));
        var html = await ListAsync(browser);
        Assert.Contains("You have no open approval requests.", html, StringComparison.Ordinal);
        Assert.False(HtmlForm.IsIn(html));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("forged")]
    public async Task A_post_without_a_valid_antiforgery_token_changes_nothing(string? antiforgery)
    {
        var (_, message) = await StartAsync(SignInHosts.Person);
        var browser = await SignedInAsync();
        var form = Form(await ListAsync(browser), message.BindingMessage);
        var fields = new Dictionary<string, string>(StringComparer.Ordinal) { ["request"] = form.Request, ["decision"] = "approve" };
        if (antiforgery is not null)
        {
            fields[form.AntiforgeryName] = antiforgery;
        }

        using var response = await browser.SendAsync(new HttpRequestMessage(HttpMethod.Post, Page) { Content = new FormUrlEncodedContent(fields) });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(CibaEndpoint.PendingStatus, await StatusAsync(message));
    }

    [Fact]
    public async Task A_person_without_a_session_signs_in_first_and_comes_back()
    {
        var (_, message) = await StartAsync(SignInHosts.Person);
        var browser = hosts.NewBrowser();

        using var page = await hosts.SignInAsync(browser, Page);

        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Equal("/approvals", browser.Visited[^1].AbsolutePath);
        Assert.Contains(browser.Visited, static address => string.Equals(address.AbsolutePath, "/signin", StringComparison.Ordinal));
        Assert.Contains(message.BindingMessage, await page.Content.ReadAsStringAsync(Cancel), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_post_after_the_session_ended_asks_to_sign_in_and_changes_nothing()
    {
        var (_, message) = await StartAsync(SignInHosts.Person);
        var browser = await SignedInAsync();
        var form = Form(await ListAsync(browser), message.BindingMessage);
        browser.ForgetCookie(SignInHosts.MagicLink, MagicLinkSession.CookieName);

        using var response = await PostAsync(browser, form, ("decision", "approve"));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("ReturnUrl=%2Fapprovals", response.Headers.Location!.OriginalString, StringComparison.Ordinal);
        Assert.Equal(CibaEndpoint.PendingStatus, await StatusAsync(message));
    }

    private async Task<Browser> SignedInAsync()
    {
        var browser = hosts.NewBrowser();
        using var page = await hosts.SignInAsync(browser, Page);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        return browser;
    }

    private static async Task<string> ListAsync(Browser browser)
    {
        using var page = await browser.NavigateAsync(Page);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        return await page.Content.ReadAsStringAsync(Cancel);
    }

    /// <summary>The part of the list that shows the request with <paramref name="bindingMessage"/>.</summary>
    private static string Item(string html, string bindingMessage) =>
        Assert.Single(html.Split("<hr>"), part => part.Contains(bindingMessage, StringComparison.Ordinal));

    private static ListForm Form(string html, string bindingMessage)
    {
        var fields = HiddenInput().Matches(Item(html, bindingMessage))
            .ToDictionary(static match => match.Groups["name"].Value, static match => WebUtility.HtmlDecode(match.Groups["value"].Value), StringComparer.Ordinal);
        var antiforgery = Assert.Single(fields, static field => !string.Equals(field.Key, "request", StringComparison.Ordinal));
        return new ListForm(antiforgery.Key, antiforgery.Value, fields["request"]);
    }

    private static Task<HttpResponseMessage> PostAsync(Browser browser, ListForm form, (string Name, string Value) button) =>
        browser.SendAsync(new HttpRequestMessage(HttpMethod.Post, Page)
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [form.AntiforgeryName] = form.AntiforgeryValue,
                ["request"] = form.Request,
                [button.Name] = button.Value,
            }),
        });

    private async Task<(string AuthReqId, ApprovalMessage Message)> StartAsync(string person, string clientId = SignInHosts.CibaClientId)
    {
        var text = "Pay " + Guid.NewGuid().ToString("N");
        using var response = await hosts.NewBrowser().SendAsync(new HttpRequestMessage(HttpMethod.Post, new Uri(SignInHosts.MagicLink, "/connect/ciba"))
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["client_id"] = clientId,
                ["client_secret"] = SignInHosts.CibaSecret,
                ["scope"] = "openid",
                ["login_hint"] = person,
                ["binding_message"] = text,
            }),
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJson(response);
        for (var i = 0; ; i++)
        {
            var mail = await hosts.Mailbox.WaitForApprovalAsync(i);
            if (string.Equals(mail.BindingMessage, text, StringComparison.Ordinal))
            {
                return (body.RootElement.GetProperty("auth_req_id").GetString()!, mail);
            }
        }
    }

    private async Task<HttpResponseMessage> RedeemAsync(string authReqId) =>
        await hosts.NewBrowser().SendAsync(new HttpRequestMessage(HttpMethod.Post, new Uri(SignInHosts.MagicLink, "/connect/token"))
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["grant_type"] = MagicLinkCiba.GrantType,
                ["client_id"] = SignInHosts.CibaClientId,
                ["client_secret"] = SignInHosts.CibaSecret,
                ["auth_req_id"] = authReqId,
            }),
        });

    private async Task<string?> StatusAsync(ApprovalMessage message)
    {
        await using var scope = hosts.MagicLinkServices.CreateAsyncScope();
        var tokens = scope.ServiceProvider.GetRequiredService<IOpenIddictTokenManager>();
        var token = await tokens.FindByIdAsync(message.RequestId, Cancel);
        return await tokens.GetStatusAsync(token!, Cancel);
    }

    [GeneratedRegex("<input type=\"hidden\" name=\"(?<name>[^\"]*)\" value=\"(?<value>[^\"]*)\">", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex HiddenInput();

    private sealed record ListForm(string AntiforgeryName, string AntiforgeryValue, string Request);
}
