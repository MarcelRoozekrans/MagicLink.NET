using MagicLink;

namespace DocsSnippets;

#region SignInEmail_ApprovalSender
public sealed class ApprovalMailServiceSender(MailServiceClient client) : IApprovalMessageSender
{
    public async ValueTask SendAsync(ApprovalMessage message, CancellationToken cancellationToken)
    {
        await client.SendApprovalAsync(message.Email, message.ClientName, message.BindingMessage, message.Link, message.ExpiresAt, cancellationToken);
    }
}
#endregion
