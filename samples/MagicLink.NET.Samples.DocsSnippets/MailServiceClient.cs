namespace DocsSnippets;

/// <summary>Stands for a mail service's client in the sender example.</summary>
public sealed class MailServiceClient
{
    /// <summary>Sends the sign-in email; here it does nothing.</summary>
    public Task SendAsync(string email, Uri link, string code, DateTimeOffset expiresAt, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>Sends the approval email; here it does nothing.</summary>
    public Task SendApprovalAsync(string email, string clientName, string bindingMessage, Uri link, DateTimeOffset expiresAt, CancellationToken cancellationToken) => Task.CompletedTask;
}
