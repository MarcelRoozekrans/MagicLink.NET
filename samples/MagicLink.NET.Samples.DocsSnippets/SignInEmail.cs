using MagicLink;

namespace DocsSnippets;

/// <summary>The examples of docs/sign-in-email.md.</summary>
internal static class SignInEmail
{
    public static void Smtp(WebApplicationBuilder builder, string smtpPassword)
    {
        #region SignInEmail_Smtp
        builder.Services.Configure<MagicLinkSmtpOptions>(smtp =>
        {
            smtp.Host = "smtp.example.com";
            smtp.Port = 587;
            smtp.Security = MagicLinkSmtpSecurity.StartTls;
            smtp.UserName = "signin@example.com";
            smtp.Password = smtpPassword;
            smtp.From = "Sign-in <signin@example.com>";
        });
        #endregion
    }

    public static void RegisterSender(WebApplicationBuilder builder)
    {
        #region SignInEmail_RegisterSender
        builder.Services.AddSingleton<ISignInMessageSender, MailServiceSender>();
        builder.Services.AddSingleton<IApprovalMessageSender, ApprovalMailServiceSender>();
        #endregion
    }
}
