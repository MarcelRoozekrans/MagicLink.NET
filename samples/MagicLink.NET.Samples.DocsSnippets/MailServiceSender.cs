using MagicLink;

namespace DocsSnippets;

#region SignInEmail_Sender
public sealed class MailServiceSender(MailServiceClient client) : ISignInMessageSender
{
    public async ValueTask SendAsync(SignInMessage message, CancellationToken cancellationToken)
    {
        await client.SendAsync(message.Email, message.Link, message.Code, message.ExpiresAt, cancellationToken);
    }
}
#endregion
