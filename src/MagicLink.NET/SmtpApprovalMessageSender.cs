using System.Globalization;
using System.Net.Security;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace MagicLink;

/// <summary>
/// The default approval sender: sends the approval email over SMTP with the settings in
/// <see cref="MagicLinkSmtpOptions"/>, like <see cref="SmtpSignInMessageSender"/>.
/// </summary>
internal sealed class SmtpApprovalMessageSender : IApprovalMessageSender
{
    private readonly IOptions<MagicLinkSmtpOptions> _options;

    /// <summary>Creates the sender; its settings are checked when MagicLink.NET starts, and read on each send.</summary>
    public SmtpApprovalMessageSender(IOptions<MagicLinkSmtpOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options;
    }

    /// <summary>Checks the server's certificate instead of the system's trusted roots; only tests set it.</summary>
    internal RemoteCertificateValidationCallback? CertificateValidation { get; init; }

    /// <inheritdoc />
    public async ValueTask SendAsync(ApprovalMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        var options = _options.Value;
        using var mail = new MimeMessage();
        mail.From.Add(MailboxAddress.Parse(options.From!));
        mail.To.Add(MailboxAddress.Parse(message.Email));
        mail.Subject = options.ApprovalSubject;
        mail.Body = new TextPart("plain") { Text = Body(message) };

        using var client = new SmtpClient();
        if (CertificateValidation is not null)
        {
            client.ServerCertificateValidationCallback = CertificateValidation;
        }

        await client.ConnectAsync(options.Host!, options.Port, SmtpSignInMessageSender.Socket(options.Security), cancellationToken).ConfigureAwait(false);
        if (options.UserName is not null)
        {
            await client.AuthenticateAsync(options.UserName, options.Password ?? string.Empty, cancellationToken).ConfigureAwait(false);
        }

        await client.SendAsync(new SendRequest(mail), cancellationToken).ConfigureAwait(false);
        await client.DisconnectAsync(quit: true, cancellationToken).ConfigureAwait(false);
    }

    private static string Body(ApprovalMessage message) => string.Create(CultureInfo.InvariantCulture, $"""
        {message.ClientName} asks you to approve this:

        {message.BindingMessage}

        To decide, open this link and press Approve or Deny on the page:
        {message.Link.AbsoluteUri}

        The request expires at {message.ExpiresAt.UtcDateTime:yyyy-MM-dd HH:mm} UTC. If you did not expect it, press Deny or ignore this email.
        """);
}
