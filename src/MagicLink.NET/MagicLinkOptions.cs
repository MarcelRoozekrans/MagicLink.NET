namespace MagicLink;

/// <summary>
/// Settings for MagicLink.NET sign-in requests.
/// </summary>
public sealed class MagicLinkOptions
{
    /// <summary>
    /// How long the short code in a sign-in email stays valid, counted from when the sign-in page answers. Defaults to
    /// 10 minutes. It must be longer than <see cref="MinimumAnswerTime"/>.
    /// </summary>
    public TimeSpan CodeLifetime { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>
    /// How many times a code may be tried before the sign-in request stops working. Defaults to 5.
    /// </summary>
    public int MaxCodeAttempts { get; set; } = 5;

    /// <summary>
    /// How many emails one address gets within <see cref="EmailLimitWindow"/>: sign-in emails and CIBA approval emails
    /// count together. Beyond that the sign-in page answers as always, but sends no email, and the CIBA backchannel
    /// endpoint refuses the request, so nobody can flood a person's mailbox. Defaults to 5.
    /// </summary>
    public int MaxEmailsPerAddress { get; set; } = 5;

    /// <summary>
    /// The sliding window <see cref="MaxEmailsPerAddress"/> counts in. Defaults to 15 minutes.
    /// </summary>
    public TimeSpan EmailLimitWindow { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>
    /// How many sign-ins one client IP address starts within <see cref="ClientLimitWindow"/> on the sign-in page, and how many
    /// CIBA requests one client id makes within it at the backchannel endpoint, for any addresses, known or
    /// not. Beyond that the sign-in page answers as always, but sends no email, and the backchannel endpoint answers 400 <c>access_denied</c>, so nobody can mail or probe many
    /// addresses from one machine. An IPv6 address counts by its /64 network. Defaults to 20.
    /// </summary>
    /// <remarks>
    /// The client's address is the connection's remote address. Behind a reverse proxy, the host must apply the
    /// forwarded headers of the proxies it trusts, or every person counts as the proxy.
    /// </remarks>
    public int MaxSignInsPerClient { get; set; } = 20;

    /// <summary>
    /// The sliding window <see cref="MaxSignInsPerClient"/> counts in: sign-ins per client IP address on the sign-in page,
    /// CIBA requests per client id at the backchannel endpoint. Defaults to 15 minutes.
    /// </summary>
    public TimeSpan ClientLimitWindow { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>
    /// The least time the sign-in page takes to answer when a person types an email address, for every address: known
    /// or not, and over a limit or not. Defaults to 500 milliseconds. Zero turns it off; it can be at most 10 seconds,
    /// and must be shorter than <see cref="CodeLifetime"/>.
    /// </summary>
    /// <remarks>
    /// The answer is the same for every address, but the work behind it is not: the source of who may sign in may take
    /// longer for an address it knows, and a known address gets an email. Waiting until this time has passed hides that
    /// difference, as long as the work fits within it; the answer then takes as long as the slower of the two, not their
    /// sum. A start that takes longer is answered when its work is done and is logged as a warning, so set this above
    /// the time the source usually takes.
    /// </remarks>
    public TimeSpan MinimumAnswerTime { get; set; } = TimeSpan.FromMilliseconds(500);
}
