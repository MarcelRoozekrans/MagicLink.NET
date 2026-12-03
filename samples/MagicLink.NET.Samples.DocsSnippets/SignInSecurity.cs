using MagicLink;

namespace DocsSnippets;

/// <summary>The examples of docs/sign-in-security.md.</summary>
internal static class SignInSecurity
{
    public static void Limits(WebApplicationBuilder builder)
    {
        #region SignInSecurity_Limits
        builder.Services.Configure<MagicLinkOptions>(options =>
        {
            options.MaxEmailsPerAddress = 5;
            options.EmailLimitWindow = TimeSpan.FromMinutes(15);
            options.MaxSignInsPerClient = 20;
            options.ClientLimitWindow = TimeSpan.FromMinutes(15);
        });
        #endregion
    }

    public static void MinimumAnswerTime(WebApplicationBuilder builder)
    {
        #region SignInSecurity_MinimumAnswerTime
        builder.Services.Configure<MagicLinkOptions>(options => options.MinimumAnswerTime = TimeSpan.FromMilliseconds(500));
        #endregion
    }
}
