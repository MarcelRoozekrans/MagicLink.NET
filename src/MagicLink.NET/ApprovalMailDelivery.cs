namespace MagicLink;

/// <summary>Hands a send to the registered <see cref="IApprovalMessageSender"/>.</summary>
internal sealed class ApprovalMailDelivery(IApprovalMessageSender sender) : IApprovalMailDelivery
{
    /// <inheritdoc />
    public ValueTask SendAsync(ApprovalMessage message, CancellationToken cancellationToken) => sender.SendAsync(message, cancellationToken);
}
