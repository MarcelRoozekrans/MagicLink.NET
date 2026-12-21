using System.Net;
using Microsoft.Extensions.DependencyInjection;
using OpenIddict.Abstractions;

namespace MagicLink.Tests.SignIn;

// docs/specs/magiclink-net-approve-an-action-through-ciba.md, criteria 2 and 4 (issue #146): a CIBA request counts toward
// the per-address email limit and the per-client-id limit.
public sealed class CibaLimitTests(DefaultLimitSignInHosts hosts) : IClassFixture<DefaultLimitSignInHosts>
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_sixth_request_for_one_address_gets_access_denied_and_stores_and_sends_nothing()
    {
        for (var i = 0; i < 5; i++)
        {
            using var ok = await PostAsync("address-" + i, SignInHosts.CibaClientId, SignInHosts.Person);
            Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        }

        await hosts.Mailbox.WaitForApprovalAsync(4);
        var queued = Queued;
        var stored = await StoredCountAsync();
        using var refused = await PostAsync("address-over", SignInHosts.CibaClientId, SignInHosts.Person);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Equal("access_denied", await Oidc.ErrorOf(refused));
        Assert.Equal(queued, Queued);
        Assert.Contains(hosts.Logs.Entries, static entry => entry.Message.Contains(SignInHosts.CibaClientId, StringComparison.Ordinal) && entry.Message.Contains("emails", StringComparison.Ordinal));
        Assert.Equal(stored, await StoredCountAsync());
        Assert.Equal(5, hosts.Mailbox.Approvals.Count(static m => m.BindingMessage.StartsWith("address-", StringComparison.Ordinal)));

        // Over the window the address may get emails again.
        hosts.Clock.Advance(TimeSpan.FromMinutes(15));
        using var later = await PostAsync("address-later", SignInHosts.CibaClientId, SignInHosts.Person);
        Assert.Equal(HttpStatusCode.OK, later.StatusCode);
    }

    [Fact]
    public async Task The_21st_request_of_one_client_id_gets_access_denied_before_the_source_is_asked()
    {
        await using (var scope = hosts.MagicLinkServices.CreateAsyncScope())
        {
            var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
            await manager.CreateAsync(new OpenIddictApplicationDescriptor
            {
                ClientId = "busy-ciba",
                ClientSecret = SignInHosts.CibaSecret,
                ClientType = OpenIddictConstants.ClientTypes.Confidential,
                Permissions = { OpenIddictConstants.Permissions.Endpoints.Token, MagicLinkCiba.Permission },
            }, Cancel);
        }

        // Unknown addresses count too, so the limit tells nothing about who exists.
        for (var i = 0; i < 20; i++)
        {
            using var response = await PostAsync("busy-" + i, "busy-ciba", "nobody" + i + "@example.com");
            Assert.Equal("unknown_user_id", await Oidc.ErrorOf(response));
        }

        var queued = Queued;
        using var refused = await PostAsync("busy-over", "busy-ciba", "nobody-over@example.com");
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Equal("access_denied", await Oidc.ErrorOf(refused));
        Assert.Equal(queued, Queued);
        Assert.Contains(hosts.Logs.Entries, static entry => entry.Message.Contains("busy-ciba", StringComparison.Ordinal));
        await using var check = hosts.MagicLinkServices.CreateAsyncScope();
        var tokens = check.ServiceProvider.GetRequiredService<IOpenIddictTokenManager>();
        await foreach (var token in tokens.FindBySubjectAsync(SignInHosts.OneGroupPerson, Cancel))
        {
            Assert.Fail("A request was stored for a refused client.");
        }

        // Another client id is not held back.
        using var other = await PostAsync("other-client", SignInHosts.CibaClientId, SignInHosts.OneGroupPerson);
        Assert.Equal(HttpStatusCode.OK, other.StatusCode);
    }

    private async Task<int> StoredCountAsync()
    {
        await using var scope = hosts.MagicLinkServices.CreateAsyncScope();
        var tokens = scope.ServiceProvider.GetRequiredService<IOpenIddictTokenManager>();
        return (int)await tokens.CountAsync(Cancel);
    }

    private int Queued => hosts.MagicLinkServices.GetRequiredService<ApprovalMailQueue>().Queued;

    private async Task<HttpResponseMessage> PostAsync(string bindingMessage, string clientId, string person) =>
        await hosts.NewBrowser().SendAsync(new HttpRequestMessage(HttpMethod.Post, new Uri(SignInHosts.MagicLink, "/connect/ciba"))
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["client_id"] = clientId,
                ["client_secret"] = SignInHosts.CibaSecret,
                ["scope"] = "openid",
                ["login_hint"] = person,
                ["binding_message"] = bindingMessage,
            }),
        });
}
