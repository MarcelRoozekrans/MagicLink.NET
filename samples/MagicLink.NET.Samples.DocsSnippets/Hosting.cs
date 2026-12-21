using System.Security.Cryptography.X509Certificates;
using MagicLink;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;

namespace DocsSnippets;

/// <summary>The examples of docs/hosting.md, and the hosting example of README.md.</summary>
internal static class Hosting
{
    public static void AddMagicLink(WebApplicationBuilder builder, X509Certificate2 signing, X509Certificate2 encryption, string storeConnectionString)
    {
        #region Hosting_AddMagicLink
        builder.Services.AddMagicLink(server => server
                .SetIssuer(new Uri("https://signin.example.com/"))
                .AddSigningCertificate(signing)
                .AddEncryptionCertificate(encryption))
            .AddCore(core => core.UsePostgreSql(store => store.ConnectionString = storeConnectionString));
        builder.Services.AddMagicLinkSignInFile(options => options.Path = "people.json");
        builder.Services.Configure<MagicLinkSmtpOptions>(smtp =>
        {
            smtp.Host = "smtp.example.com";
            smtp.From = "Sign-in <signin@example.com>";
        });

        var app = builder.Build();
        app.MapMagicLink();
        #endregion
    }

    public static void Store(IServiceCollection services, string storeConnectionString)
    {
        services.AddMagicLink(server => server.SetIssuer(new Uri("https://signin.example.com/")))
        #region Hosting_Store
            .AddCore(core => core.UsePostgreSql(store =>
            {
                store.ConnectionString = storeConnectionString;
                store.ApplyMigrationsOnStartup = true; // the default
                store.PruneExpiredData = true;         // the default
            }));
        #endregion
    }

    public static void RegisterClients(WebApplicationBuilder builder, string storeConnectionString)
    {
        #region Hosting_RegisterClients
        builder.Services.AddHostedService(services => new ClientRegistration(services, storeConnectionString));
        #endregion
    }

    public static void RegisterApi(IServiceCollection services)
    {
        #region Hosting_RegisterApi
        services.AddMagicLinkApi("https://api.example.com/", "orders.read", "orders.write");
        #endregion
    }

    public static void JwtBearerApi(WebApplicationBuilder builder)
    {
        #region Hosting_JwtBearerApi
        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.Authority = "https://signin.example.com/";
                options.Audience = "https://api.example.com/";
                options.MapInboundClaims = false;
                options.TokenValidationParameters.ValidTypes = ["at+jwt"];
            });
        builder.Services.AddAuthorization();
        #endregion
    }

    public static void DataProtection(WebApplicationBuilder builder, X509Certificate2 keyEncryptionCertificate)
    {
        #region Hosting_DataProtection
        builder.Services.AddDataProtection()
            .SetApplicationName("my-app")
            .PersistKeysToMagicLinkStore()
            .ProtectKeysWithCertificate(keyEncryptionCertificate);
        #endregion
    }

    public static void MailSender(WebApplicationBuilder builder)
    {
        #region Hosting_MailSender
        builder.Services.AddSingleton<ISignInMessageSender, MyMailServiceSender>();
        builder.Services.AddSingleton<IApprovalMessageSender, MyMailServiceSender>();
        #endregion
    }

    public static void Limits(WebApplicationBuilder builder)
    {
        #region Hosting_Limits
        builder.Services.Configure<MagicLinkOptions>(options =>
        {
            options.CodeLifetime = TimeSpan.FromMinutes(10);
            options.MaxCodeAttempts = 5;
        });
        #endregion
    }

    public static async Task<int> CheckSignIn(WebApplicationBuilder builder, string[] args)
    {
        #region Hosting_CheckSignIn
        var app = builder.Build();

        if (await CheckSignInCommand.TryRunAsync(app.Services, args, Console.Out, CancellationToken.None) is { } exitCode)
        {
            return exitCode;
        }

        app.MapMagicLink();
        await app.RunAsync();
        return 0;
        #endregion
    }

    /// <summary>Stands for the app's own sender in the mail sender example.</summary>
    private sealed class MyMailServiceSender : ISignInMessageSender, IApprovalMessageSender
    {
        public ValueTask SendAsync(SignInMessage message, CancellationToken cancellationToken) => ValueTask.CompletedTask;
        public ValueTask SendAsync(ApprovalMessage message, CancellationToken cancellationToken) => ValueTask.CompletedTask;
    }
}
