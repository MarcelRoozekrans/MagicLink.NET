using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http;

namespace MagicLink.Tests.SignIn;

// The list page reads the clock again after it checked each request, so a request can expire in between.
public sealed class ApprovalListRenderTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 5, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task A_request_that_expired_after_its_check_is_not_shown()
    {
        var html = await RenderAsync(Request("expired", Now), Request("open", Now.AddMilliseconds(1)));

        Assert.DoesNotContain("Pay expired", html, StringComparison.Ordinal);
        Assert.DoesNotContain("0 minutes left.", html, StringComparison.Ordinal);
        Assert.Contains("Pay open", html, StringComparison.Ordinal);
        Assert.Contains("1 minute left.", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task When_the_last_request_expired_after_its_check_the_list_says_there_are_none()
    {
        var html = await RenderAsync(Request("expired", Now.AddMilliseconds(-1)));

        Assert.DoesNotContain("Pay expired", html, StringComparison.Ordinal);
        Assert.Contains("You have no open approval requests.", html, StringComparison.Ordinal);
    }

    private static ApprovalPage.Found Request(string name, DateTimeOffset expiresAt) =>
        new(new object(), name, Open: true, "client", "Pay " + name, expiresAt);

    private static async Task<string> RenderAsync(params ApprovalPage.Found[] requests)
    {
        var context = new DefaultHttpContext();
        using var body = new MemoryStream();
        context.Response.Body = body;
        await SignInHtml.ApprovalListAsync(context, new AntiforgeryTokenSet("request", "cookie", "__af", "X-AF"), "person@example.com", requests, Now);
        return System.Text.Encoding.UTF8.GetString(body.ToArray());
    }
}
