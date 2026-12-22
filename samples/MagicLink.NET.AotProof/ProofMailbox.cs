using System.Collections.Concurrent;

namespace MagicLink.AotProof;

/// <summary>
/// Keeps the sign-in and approval emails to each address in memory instead of sending them, so the flow tests can type the code.
/// Proof-only: a real sender never exposes the code.
/// </summary>
internal sealed class ProofMailbox : ISignInMessageSender, IApprovalMessageSender
{
    private readonly ConcurrentDictionary<string, MailboxResponse> _last = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, ApprovalMailboxResponse> _approvals = new(StringComparer.Ordinal);

    public ValueTask SendAsync(SignInMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        _last.AddOrUpdate(message.Email, static (_, code) => new MailboxResponse(1, code), static (_, last, code) => new MailboxResponse(last.Count + 1, code), message.Code);
        return ValueTask.CompletedTask;
    }

    /// <summary>Keeps the approval email in memory, as the sign-in emails, so the flow tests can open its link.</summary>
    public ValueTask SendAsync(ApprovalMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        _approvals.AddOrUpdate(message.Email, static (_, mail) => new ApprovalMailboxResponse(1, mail.Link.AbsoluteUri, mail.BindingMessage), static (_, last, mail) => new ApprovalMailboxResponse(last.Count + 1, mail.Link.AbsoluteUri, mail.BindingMessage), message);
        return ValueTask.CompletedTask;
    }

    /// <summary>How many approval emails went to <paramref name="email"/>, and the link and message of the last one.</summary>
    public ApprovalMailboxResponse ApprovalsFor(string email) => _approvals.TryGetValue(email, out var last) ? last : new ApprovalMailboxResponse(0, Link: null, BindingMessage: null);

    /// <summary>How many emails went to <paramref name="email"/>, and the code of the last one.</summary>
    public MailboxResponse For(string email) => _last.TryGetValue(email, out var last) ? last : new MailboxResponse(0, Code: null);
}
