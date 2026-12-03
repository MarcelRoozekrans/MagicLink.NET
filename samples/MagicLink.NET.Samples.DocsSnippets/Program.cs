// docs/index.md: the getting-started host, a whole Program.cs.
using static DocsSnippets.Placeholders;

#region GettingStarted_MinimalHost
using MagicLink;

var builder = WebApplication.CreateBuilder(args);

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
app.Run();
#endregion
