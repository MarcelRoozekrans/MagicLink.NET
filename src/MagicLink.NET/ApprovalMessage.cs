namespace MagicLink;

/// <summary>What the approval email tells the person: which client asks, for what, and the link to decide it.</summary>
/// <param name="Email">The address the client named in <c>login_hint</c>, normalized.</param>
/// <param name="ClientName">The client's display name, or its client id when it has none.</param>
/// <param name="BindingMessage">The client's <c>binding_message</c>: what the person is asked to approve.</param>
/// <param name="Link">The page with the Approve and Deny buttons. Having the link is what lets a person decide.</param>
/// <param name="ExpiresAt">When the request expires and the link stops working.</param>
/// <param name="RequestId">The approval request the email belongs to, as the log names it; it decides nothing.</param>
public sealed record ApprovalMessage(string Email, string ClientName, string BindingMessage, Uri Link, DateTimeOffset ExpiresAt, string RequestId);
