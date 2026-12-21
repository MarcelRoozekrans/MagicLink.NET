using System.Net;
using Microsoft.Extensions.DependencyInjection;
using OpenIddict.Abstractions;
using static MagicLink.Tests.SignIn.Oidc;

namespace MagicLink.Tests.SignIn;

// docs/specs/magiclink-net-approve-an-action-through-ciba.md, criteria 3 and 4 (issue #147): the client collects the
// outcome at the token endpoint with the CIBA grant.
public sealed class CibaTokenTests(SignInHosts hosts) : IClassFixture<SignInHosts>
{
    private const string Client = "ciba-tokens";
    private const string OtherClient = "ciba-tokens-other";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_approved_request_gives_the_tokens_of_a_code_sign_in_once()
    {
        await EnsureClientsAsync();
        var authReqId = await StartAndDecideAsync("approve", scope: "openid email " + SignInHosts.LedgerRead);

        using var tokens = await ReadJson(await PostAsync(authReqId));
        var access = Payload(tokens.RootElement.GetProperty("access_token").GetString()!);
        var id = Payload(tokens.RootElement.GetProperty("id_token").GetString()!);
        Assert.Equal(SignInHosts.NormalizedPerson, access.RootElement.GetProperty("sub").GetString());
        Assert.Equal(SignInHosts.NormalizedPerson, access.RootElement.GetProperty("email").GetString());
        Assert.Equal(SignInHosts.PersonGroups, Strings(access.RootElement.GetProperty("groups")));
        Assert.Equal(SignInHosts.PersonGroups, Strings(id.RootElement.GetProperty("groups")));
        Assert.Equal(SignInHosts.NormalizedPerson, id.RootElement.GetProperty("sub").GetString());
        Assert.Equal(SignInHosts.NormalizedPerson, id.RootElement.GetProperty("email").GetString());
        Assert.Contains(SignInHosts.LedgerApi, access.RootElement.GetProperty("aud").ToString(), StringComparison.Ordinal);
        Assert.False(tokens.RootElement.TryGetProperty("refresh_token", out _));

        using var second = await PostAsync(authReqId);
        Assert.Equal(HttpStatusCode.BadRequest, second.StatusCode);
        Assert.Equal("invalid_grant", await ErrorOf(second));
    }

    [Fact]
    public async Task A_refresh_token_comes_only_when_offline_access_was_asked()
    {
        await EnsureClientsAsync();
        var authReqId = await StartAndDecideAsync("approve", scope: "openid offline_access");
        using var tokens = await ReadJson(await PostAsync(authReqId));
        Assert.True(tokens.RootElement.TryGetProperty("refresh_token", out _));
    }

    [Fact]
    public async Task A_client_that_lost_the_refresh_token_grant_gets_tokens_without_a_refresh_token()
    {
        await EnsureClientsAsync();
        var authReqId = await StartAndDecideAsync("approve", scope: "openid offline_access");
        await using (var scope = hosts.MagicLinkServices.CreateAsyncScope())
        {
            var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
            var application = (await manager.FindByClientIdAsync(Client, Cancel))!;
            var descriptor = new OpenIddictApplicationDescriptor();
            await manager.PopulateAsync(descriptor, application, Cancel);
            descriptor.Permissions.Remove(OpenIddictConstants.Permissions.GrantTypes.RefreshToken);
            await manager.UpdateAsync(application, descriptor, Cancel);
        }

        try
        {
            using var response = await PostAsync(authReqId);
            using var tokens = await ReadJson(response);
            Assert.True(tokens.RootElement.TryGetProperty("access_token", out _));
            Assert.True(tokens.RootElement.TryGetProperty("id_token", out _));
            Assert.False(tokens.RootElement.TryGetProperty("refresh_token", out _));
        }
        finally
        {
            await using var scope = hosts.MagicLinkServices.CreateAsyncScope();
            var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
            var application = (await manager.FindByClientIdAsync(Client, Cancel))!;
            var descriptor = new OpenIddictApplicationDescriptor();
            await manager.PopulateAsync(descriptor, application, Cancel);
            descriptor.Permissions.Add(OpenIddictConstants.Permissions.GrantTypes.RefreshToken);
            await manager.UpdateAsync(application, descriptor, Cancel);
        }
    }

    [Fact]
    public async Task A_pending_request_gets_authorization_pending_and_a_quick_second_poll_slow_down()
    {
        await EnsureClientsAsync();
        var authReqId = await StartAsync();

        using var first = await PostAsync(authReqId);
        Assert.Equal("authorization_pending", await ErrorOf(first));
        using var quick = await PostAsync(authReqId);
        Assert.Equal("slow_down", await ErrorOf(quick));

        hosts.Clock.Advance(TimeSpan.FromSeconds(CibaEndpoint.IntervalSeconds + 1));
        using var later = await PostAsync(authReqId);
        Assert.Equal("authorization_pending", await ErrorOf(later));
    }

    [Fact]
    public async Task A_decision_that_meets_a_poll_writing_the_same_entry_still_decides()
    {
        await EnsureClientsAsync();
        var conflicts = hosts.RaceConflicts;

        // A poll of the client writes the pending entry between the page's read and its write.
        var authReqId = await StartAndDecideAsync("approve", raceTheDecision: id => hosts.ChangeTokenAsync(id, static descriptor =>
            descriptor.Properties["last_poll"] = System.Text.Json.JsonSerializer.SerializeToElement("2000-01-01T00:00:00.0000000+00:00")));
        Assert.Equal(conflicts + 1, hosts.RaceConflicts); // the decision's write met the poll

        using var tokens = await ReadJson(await PostAsync(authReqId));
        Assert.True(tokens.RootElement.TryGetProperty("access_token", out _));
    }

    [Fact]
    public async Task A_poll_that_meets_the_decision_answers_from_the_decided_entry()
    {
        await EnsureClientsAsync();
        var authReqId = await StartAsync();
        var conflicts = hosts.RaceConflicts;

        // The person approves between the poll's read and its write.
        hosts.RaceNextTokenUpdate(id => hosts.ChangeTokenAsync(id, Approve));
        using var poll = await PostAsync(authReqId);

        Assert.Equal(conflicts + 1, hosts.RaceConflicts); // the poll's write met the decision
        Assert.Equal(HttpStatusCode.OK, poll.StatusCode);
        using var tokens = await ReadJson(poll);
        Assert.True(tokens.RootElement.TryGetProperty("access_token", out _));
    }

    [Fact]
    public async Task A_poll_whose_last_attempt_meets_the_decision_answers_from_the_decided_entry()
    {
        await EnsureClientsAsync();
        var authReqId = await StartAsync();

        // Other polls win the first writes; the person's approval wins the last one.
        for (var i = 0; i < 3; i++)
        {
            hosts.RaceNextTokenUpdate(id => hosts.ChangeTokenAsync(id, static descriptor => descriptor.Properties["other_poll"] = System.Text.Json.JsonSerializer.SerializeToElement(Guid.NewGuid().ToString("N"))));
        }

        hosts.RaceNextTokenUpdate(id => hosts.ChangeTokenAsync(id, Approve));
        using var poll = await PostAsync(authReqId);

        Assert.Null(hosts.TakeRace());
        Assert.Equal(HttpStatusCode.OK, poll.StatusCode);
    }

    [Fact]
    public async Task A_poll_sooner_than_the_interval_writes_nothing()
    {
        await EnsureClientsAsync();
        var authReqId = await StartAsync();
        using var first = await PostAsync(authReqId);
        Assert.Equal("authorization_pending", await ErrorOf(first));

        var updates = hosts.TokenUpdates;
        using var quick = await PostAsync(authReqId);
        Assert.Equal("slow_down", await ErrorOf(quick));
        Assert.Equal(updates, hosts.TokenUpdates);
    }

    [Fact]
    public async Task A_request_that_expires_while_its_tokens_are_made_gets_expired_token()
    {
        await EnsureClientsAsync();
        var authReqId = await StartAndDecideAsync("approve");

        hosts.DuringNextLookUp = () => hosts.Clock.Advance(TimeSpan.FromSeconds(601));
        using var response = await PostAsync(authReqId);
        Assert.Equal("expired_token", await ErrorOf(response));
    }

    [Fact]
    public async Task The_tokens_carry_the_time_of_the_approval_as_auth_time()
    {
        await EnsureClientsAsync();
        var authReqId = await StartAndDecideAsync("approve");
        var approvedAt = ApprovalPage.DecidedAt(await DescriptorAsync(authReqId));
        Assert.NotNull(approvedAt);
        hosts.Clock.Advance(TimeSpan.FromSeconds(120));

        using var tokens = await ReadJson(await PostAsync(authReqId));
        var id = Payload(tokens.RootElement.GetProperty("id_token").GetString()!);
        Assert.Equal(approvedAt.Value.ToUnixTimeSeconds(), id.RootElement.GetProperty("auth_time").GetInt64());
    }

    [Fact]
    public async Task An_approved_request_without_an_approval_time_gets_invalid_grant_and_stays_unredeemed()
    {
        await EnsureClientsAsync();
        var authReqId = await StartAndDecideAsync("approve");

        // As a request approved before the approval time was stored.
        Assert.NotNull(ApprovalPage.DecidedAt(await DescriptorAsync(authReqId)));
        await hosts.ChangeTokenAsync(await IdAsync(authReqId), static descriptor => descriptor.Properties.Remove(ApprovalPage.DecidedAtProperty));

        using var response = await PostAsync(authReqId);
        Assert.Equal("invalid_grant", await ErrorOf(response));
        Assert.Equal(ApprovalPage.ApprovedStatus, (await DescriptorAsync(authReqId)).Status);
    }

    private async Task<string> IdAsync(string authReqId)
    {
        await using var scope = hosts.MagicLinkServices.CreateAsyncScope();
        var tokens = scope.ServiceProvider.GetRequiredService<IOpenIddictTokenManager>();
        var token = await tokens.FindByReferenceIdAsync(CibaEndpoint.Hash(authReqId), Cancel) ?? throw new InvalidOperationException("The request is gone.");
        return (await tokens.GetIdAsync(token, Cancel))!;
    }

    private async Task<OpenIddictTokenDescriptor> DescriptorAsync(string authReqId)
    {
        await using var scope = hosts.MagicLinkServices.CreateAsyncScope();
        var tokens = scope.ServiceProvider.GetRequiredService<IOpenIddictTokenManager>();
        var token = await tokens.FindByReferenceIdAsync(CibaEndpoint.Hash(authReqId), Cancel) ?? throw new InvalidOperationException("The request is gone.");
        var descriptor = new OpenIddictTokenDescriptor();
        await tokens.PopulateAsync(descriptor, token, Cancel);
        return descriptor;
    }

    private void Approve(OpenIddictTokenDescriptor descriptor)
    {
        descriptor.Status = ApprovalPage.ApprovedStatus;
        descriptor.Properties[ApprovalPage.DecidedAtProperty] = System.Text.Json.JsonSerializer.SerializeToElement(hosts.Clock.GetUtcNow().ToString("O", System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task A_denied_request_gets_access_denied()
    {
        await EnsureClientsAsync();
        var authReqId = await StartAndDecideAsync("deny");
        using var response = await PostAsync(authReqId);
        Assert.Equal("access_denied", await ErrorOf(response));
    }

    [Fact]
    public async Task An_expired_request_gets_expired_token()
    {
        await EnsureClientsAsync();
        var authReqId = await StartAsync();
        hosts.Clock.Advance(TimeSpan.FromSeconds(601));
        using var response = await PostAsync(authReqId);
        Assert.Equal("expired_token", await ErrorOf(response));
    }

    [Fact]
    public async Task A_person_the_source_no_longer_allows_gets_no_tokens_and_the_refusal_is_logged()
    {
        await EnsureClientsAsync();
        var authReqId = await StartAndDecideAsync("approve", person: SignInHosts.RemovedLaterPerson);
        await hosts.RemoveFromFileAsync(SignInHosts.RemovedLaterPerson);

        using var response = await PostAsync(authReqId);
        Assert.Equal("access_denied", await ErrorOf(response));
        Assert.Contains(hosts.Logs.Entries, static entry => entry.Message.Contains("CIBA request was redeemed for a person who may no longer sign in", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_unknown_id_or_one_of_another_client_gets_invalid_grant_and_a_client_without_the_permission_unauthorized_client()
    {
        await EnsureClientsAsync();
        var authReqId = await StartAndDecideAsync("approve");

        using var unknown = await PostAsync("unknown-" + Guid.NewGuid().ToString("N"));
        Assert.Equal("invalid_grant", await ErrorOf(unknown));
        using var other = await PostAsync(authReqId, OtherClient);
        Assert.Equal("invalid_grant", await ErrorOf(other));
        using var noCiba = await PostAsync(authReqId, SignInHosts.NoCibaClientId);
        Assert.Equal("unauthorized_client", await ErrorOf(noCiba));

        // The refused attempts did not use the request up.
        using var tokens = await ReadJson(await PostAsync(authReqId));
        Assert.True(tokens.RootElement.TryGetProperty("access_token", out _));
    }

    private async Task EnsureClientsAsync()
    {
        await using var scope = hosts.MagicLinkServices.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
        foreach (var id in new[] { Client, OtherClient })
        {
            if (await manager.FindByClientIdAsync(id, Cancel) is not null)
            {
                continue;
            }

            await manager.CreateAsync(new OpenIddictApplicationDescriptor
            {
                ClientId = id,
                ClientSecret = SignInHosts.CibaSecret,
                ClientType = OpenIddictConstants.ClientTypes.Confidential,
                Permissions =
                {
                    OpenIddictConstants.Permissions.Endpoints.Token,
                    MagicLinkCiba.Permission,
                    OpenIddictConstants.Permissions.GrantTypes.RefreshToken,
                    OpenIddictConstants.Permissions.Scopes.Email,
                    OpenIddictConstants.Permissions.Prefixes.Scope + SignInHosts.LedgerRead,
                },
            }, Cancel);
        }
    }

    private async Task<string> StartAsync(string scope = "openid", string person = SignInHosts.Person)
    {
        var text = "Pay " + Guid.NewGuid().ToString("N");
        using var response = await hosts.NewBrowser().SendAsync(new HttpRequestMessage(HttpMethod.Post, new Uri(SignInHosts.MagicLink, "/connect/ciba"))
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["client_id"] = Client,
                ["client_secret"] = SignInHosts.CibaSecret,
                ["scope"] = scope,
                ["login_hint"] = person,
                ["binding_message"] = text,
            }),
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJson(response);
        _lastText = text;
        return body.RootElement.GetProperty("auth_req_id").GetString()!;
    }

    private string _lastText = "";

    private async Task<string> StartAndDecideAsync(string decision, string scope = "openid", string person = SignInHosts.Person, Func<string, Task>? raceTheDecision = null)
    {
        var authReqId = await StartAsync(scope, person);
        ApprovalMessage? mail = null;
        for (var i = 0; mail is null || !string.Equals(mail.BindingMessage, _lastText, StringComparison.Ordinal); i++)
        {
            mail = await hosts.Mailbox.WaitForApprovalAsync(i);
        }

        var browser = hosts.NewBrowser();
        using var page = await browser.NavigateAsync(mail.Link);
        var form = await HtmlForm.ReadAsync(page);
        if (raceTheDecision is not null)
        {
            hosts.RaceNextTokenUpdate(raceTheDecision);
        }

        using var decided = await form.SubmitAsync(browser, ("decision", decision));
        Assert.Equal(HttpStatusCode.OK, decided.StatusCode);
        return authReqId;
    }

    private async Task<HttpResponseMessage> PostAsync(string authReqId, string clientId = Client) =>
        await hosts.NewBrowser().SendAsync(new HttpRequestMessage(HttpMethod.Post, new Uri(SignInHosts.MagicLink, "/connect/token"))
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["grant_type"] = MagicLinkCiba.GrantType,
                ["client_id"] = clientId,
                ["client_secret"] = SignInHosts.CibaSecret,
                ["auth_req_id"] = authReqId,
            }),
        });
}
