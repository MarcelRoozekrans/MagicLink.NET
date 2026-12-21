using System.Net;
using Microsoft.Extensions.DependencyInjection;
using OpenIddict.Abstractions;

namespace MagicLink.Tests.SignIn;

// docs/specs/magiclink-net-approve-an-action-through-ciba.md, criteria 2 and 4 (issue #146).
public sealed class CibaApprovalTests(SignInHosts hosts) : IClassFixture<SignInHosts>
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private int ApprovalsQueued => hosts.MagicLinkServices.GetRequiredService<ApprovalMailQueue>().Queued;

    [Fact]
    public async Task An_accepted_request_queues_one_email_with_the_client_the_binding_message_the_expiry_and_the_link()
    {
        var message = "Pay " + Guid.NewGuid().ToString("N");
        var before = ApprovalsQueued;
        using var response = await PostAsync(message);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(before + 1, ApprovalsQueued);

        var mail = await FindAsync(message);
        Assert.Equal(SignInHosts.NormalizedPerson, mail.Email);
        Assert.Equal(SignInHosts.CibaClientId, mail.ClientName); // no display name: the client id
        Assert.Equal(message, mail.BindingMessage);
        Assert.InRange(mail.ExpiresAt, hosts.Clock.GetUtcNow().AddSeconds(590), hosts.Clock.GetUtcNow().AddSeconds(601));
        Assert.StartsWith("https://magiclink.test/approve?token=", mail.Link.AbsoluteUri, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_client_with_a_display_name_is_named_by_it()
    {
        await using (var scope = hosts.MagicLinkServices.CreateAsyncScope())
        {
            var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
            await manager.CreateAsync(new OpenIddictApplicationDescriptor
            {
                ClientId = "named-ciba",
                ClientSecret = SignInHosts.CibaSecret,
                ClientType = OpenIddictConstants.ClientTypes.Confidential,
                DisplayName = "Bank App",
                Permissions = { OpenIddictConstants.Permissions.Endpoints.Token, MagicLinkCiba.Permission },
            }, Cancel);
        }

        var message = "Named " + Guid.NewGuid().ToString("N");
        using var response = await PostAsync(message, clientId: "named-ciba");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Bank App", (await FindAsync(message)).ClientName);
    }

    [Fact]
    public async Task A_refused_request_sends_no_email()
    {
        var before = ApprovalsQueued;
        using var unknown = await PostAsync("x", person: SignInHosts.UnlistedPerson);
        using var badSecret = await PostAsync("x", secret: "wrong");
        Assert.Equal(before, ApprovalsQueued);
    }

    [Fact]
    public async Task Opening_the_link_shows_the_request_and_decides_nothing_also_when_opened_twice()
    {
        var (link, message) = await StartAsync();
        for (var i = 0; i < 2; i++)
        {
            using var page = await hosts.NewBrowser().NavigateAsync(link);
            Assert.Equal(HttpStatusCode.OK, page.StatusCode);
            var html = await page.Content.ReadAsStringAsync(Cancel);
            Assert.Contains(message.BindingMessage, html, StringComparison.Ordinal);
            Assert.Contains(SignInHosts.CibaClientId, html, StringComparison.Ordinal);
            Assert.Contains(">Approve<", html, StringComparison.Ordinal);
            Assert.Contains(">Deny<", html, StringComparison.Ordinal);
        }

        Assert.Equal(CibaEndpoint.PendingStatus, await StatusAsync(message));
    }

    [Theory]
    [InlineData("approve", "approved")]
    [InlineData("deny", "denied")]
    public async Task A_button_decides_once_and_a_second_post_changes_nothing(string decision, string status)
    {
        var (link, message) = await StartAsync();
        var browser = hosts.NewBrowser();
        using var page = await browser.NavigateAsync(link);
        var form = await HtmlForm.ReadAsync(page);

        using var first = await form.SubmitAsync(browser, ("decision", decision));
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(status, await StatusAsync(message));

        var other = string.Equals(decision, "approve", StringComparison.Ordinal) ? "deny" : "approve";
        using var second = await form.SubmitAsync(browser, ("decision", other));
        Assert.Equal(HttpStatusCode.Gone, second.StatusCode);
        Assert.Contains("already decided", await second.Content.ReadAsStringAsync(Cancel), StringComparison.Ordinal);
        Assert.Equal(status, await StatusAsync(message));

        using var reopened = await hosts.NewBrowser().NavigateAsync(link);
        Assert.Equal(HttpStatusCode.Gone, reopened.StatusCode);
    }

    [Fact]
    public async Task A_post_without_a_valid_antiforgery_token_changes_nothing()
    {
        var (link, message) = await StartAsync();
        var token = Uri.UnescapeDataString(link.Query["?token=".Length..]);
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(SignInHosts.MagicLink, "/approve"))
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>(StringComparer.Ordinal) { ["token"] = token, ["decision"] = "approve" }),
        };
        using var response = await hosts.NewBrowser().SendAsync(request);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(CibaEndpoint.PendingStatus, await StatusAsync(message));
    }

    [Fact]
    public async Task An_expired_request_and_an_unknown_value_show_the_same_page_and_a_post_changes_nothing()
    {
        var (link, message) = await StartAsync();
        var browser = hosts.NewBrowser();
        using var page = await browser.NavigateAsync(link);
        var form = await HtmlForm.ReadAsync(page);

        var unknown = new Uri(SignInHosts.MagicLink, "/approve?token=" + Uri.EscapeDataString(Guid.NewGuid().ToString("N") + ".abc"));
        using var unknownPage = await hosts.NewBrowser().NavigateAsync(unknown);
        var unknownHtml = await unknownPage.Content.ReadAsStringAsync(Cancel);

        hosts.Clock.Advance(TimeSpan.FromSeconds(601));
        using var expired = await hosts.NewBrowser().NavigateAsync(link);
        Assert.Equal(unknownPage.StatusCode, expired.StatusCode);
        Assert.Equal(unknownHtml, await expired.Content.ReadAsStringAsync(Cancel));

        using var post = await form.SubmitAsync(browser, ("decision", "approve"));
        Assert.Equal(HttpStatusCode.Gone, post.StatusCode);
        Assert.Equal(CibaEndpoint.PendingStatus, await StatusAsync(message));
    }

    [Fact]
    public async Task Neither_the_link_nor_its_value_is_logged()
    {
        var (link, message) = await StartAsync();
        var value = Uri.UnescapeDataString(link.Query["?token=".Length..]);
        var secret = value[(value.IndexOf('.', StringComparison.Ordinal) + 1)..];

        // Every path that handles the value: sending the email, opening the page, a post refused by antiforgery, and the decision.
        await WaitForLogAsync("The approval email for request " + message.RequestId + " was sent.");
        var browser = hosts.NewBrowser();
        using var page = await browser.NavigateAsync(link);
        var form = await HtmlForm.ReadAsync(page);
        using (var forged = new HttpRequestMessage(HttpMethod.Post, new Uri(SignInHosts.MagicLink, "/approve"))
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>(StringComparer.Ordinal) { ["token"] = value, ["decision"] = "approve" }),
        })
        {
            using var refused = await hosts.NewBrowser().SendAsync(forged);
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        }

        using var decided = await form.SubmitAsync(browser, ("decision", "approve"));
        Assert.Equal(HttpStatusCode.OK, decided.StatusCode);
        await WaitForLogAsync("Approval request " + message.RequestId + " was decided: approved.");

        // MagicLink.NET's own entries; the framework's request log of the web server is the host's to configure.
        Assert.DoesNotContain(hosts.Logs.Entries, entry => entry.Category.StartsWith("MagicLink", StringComparison.Ordinal) && entry.Message.Contains(secret, StringComparison.Ordinal));
    }

    private async Task WaitForLogAsync(string text)
    {
        // The worker logs after the mailbox has the email, so the entry can trail the test by a moment.
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        while (!Logged(text))
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), timeout.Token);
        }
    }

    private bool Logged(string text)
    {
        foreach (var entry in hosts.Logs.Entries)
        {
            if (entry.Category.StartsWith("MagicLink", StringComparison.Ordinal) && string.Equals(entry.Message, text, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private async Task<(Uri Link, ApprovalMessage Message)> StartAsync()
    {
        var text = "Do " + Guid.NewGuid().ToString("N");
        using var response = await PostAsync(text);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var mail = await FindAsync(text);
        return (mail.Link, mail);
    }

    private async Task<ApprovalMessage> FindAsync(string bindingMessage)
    {
        for (var i = 0; ; i++)
        {
            var mail = (await hosts.Mailbox.WaitForApprovalAsync(i));
            if (string.Equals(mail.BindingMessage, bindingMessage, StringComparison.Ordinal))
            {
                return mail;
            }
        }
    }

    private async Task<string?> StatusAsync(ApprovalMessage message)
    {
        await using var scope = hosts.MagicLinkServices.CreateAsyncScope();
        var tokens = scope.ServiceProvider.GetRequiredService<IOpenIddictTokenManager>();
        var token = await tokens.FindByIdAsync(message.RequestId, Cancel);
        return await tokens.GetStatusAsync(token!, Cancel);
    }

    private async Task<HttpResponseMessage> PostAsync(string bindingMessage, string clientId = SignInHosts.CibaClientId, string secret = SignInHosts.CibaSecret, string person = SignInHosts.Person) =>
        await hosts.NewBrowser().SendAsync(new HttpRequestMessage(HttpMethod.Post, new Uri(SignInHosts.MagicLink, "/connect/ciba"))
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["client_id"] = clientId,
                ["client_secret"] = secret,
                ["scope"] = "openid",
                ["login_hint"] = person,
                ["binding_message"] = bindingMessage,
            }),
        });
}
