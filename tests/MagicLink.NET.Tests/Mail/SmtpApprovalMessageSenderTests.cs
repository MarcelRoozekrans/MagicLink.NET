using Microsoft.Extensions.Options;

namespace MagicLink.Tests.Mail;

// The approval email over SMTP, next to SmtpSignInMessageSenderTests (issue #146).
public sealed class SmtpApprovalMessageSenderTests
{
    private static readonly ApprovalMessage Message = new(
        "person@example.com",
        "Bank App",
        "Transfer 10 euro to Alice",
        new Uri("https://magiclink.test/approve?token=abc.def"),
        new DateTimeOffset(2026, 11, 21, 14, 5, 0, TimeSpan.Zero),
        "request-1");

    [Fact]
    public async Task The_approval_email_goes_out_over_smtp_with_client_message_expiry_and_link()
    {
        await using var server = new FakeSmtpServer();
        var sender = new SmtpApprovalMessageSender(Options.Create(new MagicLinkSmtpOptions
        {
            Host = "127.0.0.1",
            Port = server.Port,
            Security = MagicLinkSmtpSecurity.None,
            From = "Sign-in <signin@example.com>",
        }));

        await sender.SendAsync(Message, TestContext.Current.CancellationToken);

        var received = Assert.Single(server.Messages);
        Assert.Contains("<person@example.com>", received.To, StringComparison.Ordinal);
        Assert.Contains("Subject: Approval needed", received.Data, StringComparison.Ordinal);
        var body = Mime.Body(received.Data);
        Assert.Contains("Bank App", body, StringComparison.Ordinal);
        Assert.Contains("Transfer 10 euro to Alice", body, StringComparison.Ordinal);
        Assert.Contains("2026-11-21 14:05 UTC", body, StringComparison.Ordinal);
        Assert.Contains(Message.Link.AbsoluteUri, body, StringComparison.Ordinal);
    }
}
