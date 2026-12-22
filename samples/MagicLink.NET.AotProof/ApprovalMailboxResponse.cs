namespace MagicLink.AotProof;

/// <summary>The answer of <c>/proof/approvals</c>.</summary>
/// <param name="Count">How many approval emails went to the address.</param>
/// <param name="Link">The link in the last of them; null when none went.</param>
/// <param name="BindingMessage">What the last of them asks the person to approve; null when none went.</param>
public sealed record ApprovalMailboxResponse(int Count, string? Link, string? BindingMessage);
