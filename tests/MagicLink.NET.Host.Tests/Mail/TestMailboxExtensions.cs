namespace MagicLink.Host.Tests.Mail;

internal static class TestMailboxExtensions
{
    private const string CodeIntro = "Or type this code there:";

    /// <summary>The code of the first email to <paramref name="email"/> after the <paramref name="sentBefore"/> emails before it.</summary>
    public static async Task<string> WaitForCodeAsync(this ITestMailbox mailbox, string email, int sentBefore)
    {
        for (var attempt = 0; attempt < 200; attempt++)
        {
            var emails = await mailbox.ReadAsync(email);
            if (emails.Count > sentBefore)
            {
                return CodeIn(emails[sentBefore]);
            }

            await Task.Delay(50, TestContext.Current.CancellationToken);
        }

        throw new TimeoutException($"No sign-in email to {email} arrived within 10 seconds.");
    }

    /// <summary>
    /// The link of the approval email to <paramref name="email"/> that asks for <paramref name="bindingMessage"/>, after the
    /// <paramref name="sentBefore"/> emails before it.
    /// </summary>
    public static async Task<Uri> WaitForApprovalLinkAsync(this ITestMailbox mailbox, string email, int sentBefore, string bindingMessage)
    {
        for (var attempt = 0; attempt < 200; attempt++)
        {
            var emails = await mailbox.ReadAsync(email);
            for (var index = sentBefore; index < emails.Count; index++)
            {
                if (emails[index].Contains(bindingMessage, StringComparison.Ordinal))
                {
                    return LinkIn(emails[index]);
                }
            }

            await Task.Delay(50, TestContext.Current.CancellationToken);
        }

        throw new TimeoutException($"No approval email to {email} arrived within 10 seconds.");
    }

    private static Uri LinkIn(string text)
    {
        var lines = text.ReplaceLineEndings("\n").Split('\n');
        var intro = Array.FindIndex(lines, static line => line.Trim().StartsWith("To decide, open this link", StringComparison.Ordinal));
        Assert.True(intro >= 0 && intro + 1 < lines.Length, "The email has no link: " + text);
        return new Uri(lines[intro + 1].Trim());
    }

    private static string CodeIn(string text)
    {
        var lines = text.ReplaceLineEndings("\n").Split('\n');
        var intro = Array.FindIndex(lines, static line => string.Equals(line.Trim(), CodeIntro, StringComparison.Ordinal));
        Assert.True(intro >= 0 && intro + 1 < lines.Length, "The email has no code: " + text);
        return lines[intro + 1].Trim();
    }
}
