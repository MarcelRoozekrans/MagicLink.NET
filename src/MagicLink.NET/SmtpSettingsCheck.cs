using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MimeKit;

namespace MagicLink;

/// <summary>
/// Checks <see cref="MagicLinkSmtpOptions"/> when MagicLink.NET starts, but only while SMTP is the sender in use: an
/// operator who registers an own sender needs none of these settings.
/// </summary>
/// <remarks>
/// The sender is looked up while validating, not injected: the SMTP sender itself depends on these options, so
/// injecting it would make the options depend on themselves.
/// </remarks>
internal sealed class SmtpSettingsCheck(IServiceProvider services) : IValidateOptions<MagicLinkSmtpOptions>
{
    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, MagicLinkSmtpOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var signInSmtp = services.GetRequiredService<ISignInMessageSender>() is SmtpSignInMessageSender;
        var approvalSmtp = services.GetRequiredService<IApprovalMessageSender>() is SmtpApprovalMessageSender;
        if (!signInSmtp && !approvalSmtp)
        {
            return ValidateOptionsResult.Skip;
        }

        var failures = new List<string>();
        if (string.IsNullOrWhiteSpace(options.Host))
        {
            failures.Add($"MagicLink.NET sends {Needs(signInSmtp, approvalSmtp)} over SMTP unless another sender is registered, so MagicLinkSmtpOptions.Host must be set. To avoid SMTP, register your own {Replace(signInSmtp, approvalSmtp)}.");
        }

        if (options.Port is <= 0 or > ushort.MaxValue)
        {
            failures.Add("MagicLinkSmtpOptions.Port must be between 1 and 65535.");
        }

        if (!Enum.IsDefined(options.Security))
        {
            failures.Add("MagicLinkSmtpOptions.Security must be StartTls, ImplicitTls or None.");
        }

        if (options.From is null || !MailboxAddress.TryParse(options.From, out _))
        {
            failures.Add("MagicLinkSmtpOptions.From must be the email address the email is sent from.");
        }

        if (string.IsNullOrWhiteSpace(options.Subject))
        {
            failures.Add("MagicLinkSmtpOptions.Subject must not be empty.");
        }

        if (string.IsNullOrWhiteSpace(options.ApprovalSubject))
        {
            failures.Add("MagicLinkSmtpOptions.ApprovalSubject must not be empty.");
        }

        if (failures.Count == 0)
        {
            return ValidateOptionsResult.Success;
        }

        var note = $" MagicLink.NET sends {Needs(signInSmtp, approvalSmtp)} over SMTP; to avoid SMTP, register your own {Replace(signInSmtp, approvalSmtp)}.";
        return ValidateOptionsResult.Fail(failures.Select(failure => failure.Contains("over SMTP unless", StringComparison.Ordinal) ? failure : failure + note));
    }

    private static string Needs(bool signIn, bool approval) => signIn && approval ? "the sign-in email (ISignInMessageSender) and the approval email (IApprovalMessageSender)" : signIn ? "the sign-in email (ISignInMessageSender)" : "the approval email (IApprovalMessageSender)";

    private static string Replace(bool signIn, bool approval) => signIn && approval ? "ISignInMessageSender and IApprovalMessageSender" : signIn ? "ISignInMessageSender" : "IApprovalMessageSender";
}

