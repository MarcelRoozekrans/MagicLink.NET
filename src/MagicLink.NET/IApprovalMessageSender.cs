namespace MagicLink;

/// <summary>
/// Sends the approval email of a CIBA request. The default sends it over SMTP with the settings in
/// <see cref="MagicLinkSmtpOptions"/>; registering another implementation replaces it, as for
/// <see cref="ISignInMessageSender"/>.
/// </summary>
/// <remarks>
/// The backchannel endpoint does not wait for this: it hands the message to a queue inside the process, and a background
/// service calls the sender, retries a failed send a few times and then logs it. A sender should throw when a send fails
/// so it is retried, and stop promptly when its token is cancelled. Never log <see cref="ApprovalMessage.Link"/>: it
/// lets whoever has it decide the request.
/// </remarks>
public interface IApprovalMessageSender
{
    /// <summary>Sends <paramref name="message"/> to its address; throws when that fails.</summary>
    ValueTask SendAsync(ApprovalMessage message, CancellationToken cancellationToken);
}
