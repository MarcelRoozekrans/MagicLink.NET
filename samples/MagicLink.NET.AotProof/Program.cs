using System.Security.Claims;
using MagicLink;
using MagicLink.AotProof;
using Microsoft.AspNetCore.DataProtection;
using OpenIddict.Abstractions;
using OpenIddict.Validation.AspNetCore;
using static OpenIddict.Abstractions.OpenIddictConstants;

// Proof that MagicLink.NET runs under Native AOT (issues #1 and #11, ADR-016): an app with an API of its own hosts
// MagicLink.NET through the public hosting API, on the PostgreSQL store. Everything marked proof-only here is a shortcut
// for the proof and never belongs in src/.
var builder = WebApplication.CreateSlimBuilder(args);

builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.TypeInfoResolverChain.Insert(0, ProofJsonContext.Default));

var postgres = builder.Configuration[ProofClients.PostgresSetting];
if (string.IsNullOrWhiteSpace(postgres))
{
    throw new InvalidOperationException($"Set {ProofClients.PostgresSetting} to the PostgreSQL database the proof runs on.");
}

var issuer = new Uri(builder.Configuration[ProofClients.IssuerSetting] ?? "http://localhost/");

builder.Services.AddMagicLink(server =>
    {
        server.SetIssuer(issuer);

        // Proof-only: keys live in memory, and CI calls the native binary over plain HTTP.
        server.AddEphemeralEncryptionKey()
            .AddEphemeralSigningKey();
        server.UseAspNetCore()
            .DisableTransportSecurityRequirement();
    })
    .AddCore(core => core.UsePostgreSql(store => store.ConnectionString = postgres))
    .AddValidation(validation =>
    {
        validation.UseLocalServer();
        validation.UseAspNetCore();
    });

// The key ring of Data Protection, which protects the session cookie and the sign-in forms, lives in the store, through
// the public opt-in an app uses. Proof-only: the keys are not encrypted; a real app adds ProtectKeysWithCertificate.
builder.Services.AddDataProtection()
    .SetApplicationName("MagicLink.NET.AotProof")
    .PersistKeysToMagicLinkStore();

// Proof-only: every flow test mails the same person, so the default of 5 emails per 15 minutes would run out.
builder.Services.Configure<MagicLinkOptions>(options => options.MaxEmailsPerAddress = 50);

// The app's own API, registered with its audience and scope; discovery lists the scope.
builder.Services.AddMagicLinkApi(ProofClients.ApiAudience, ProofClients.ApiScope);

// Proof-only: one person may sign in, and the sign-in email stays in memory, where the flow tests read the code.
builder.Services.AddMagicLinkSignInSource<ProofSignInSource>();
builder.Services.AddSingleton<ProofMailbox>();
builder.Services.AddSingleton<ISignInMessageSender>(static services => services.GetRequiredService<ProofMailbox>());
builder.Services.AddSingleton<IApprovalMessageSender>(static services => services.GetRequiredService<ProofMailbox>());

// Registered after the store, so the migrations have run when the client is registered.
builder.Services.AddHostedService<ProofClientRegistration>();

// The app's own API checks MagicLink.NET's access tokens; its default scheme stays its own.
builder.Services.AddAuthentication(OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme);
builder.Services.AddAuthorization();

var app = builder.Build();

app.MapMagicLink();

app.MapGet("/api/me", (ClaimsPrincipal user) => new MeResponse(user.GetClaim(Claims.Subject), [.. user.GetClaims(ProofClients.GroupsClaim)]))
    .RequireAuthorization();

// Proof-only: the sign-in emails to an address, whose code a person would read in their mailbox.
app.MapGet("/proof/mailbox", (string email, ProofMailbox mailbox) => mailbox.For(email));

// Proof-only: the approval emails to an address, whose link a person would open in their mailbox.
app.MapGet("/proof/approvals", (string email, ProofMailbox mailbox) => mailbox.ApprovalsFor(email));

await app.RunAsync().ConfigureAwait(false);

/// <summary>Exposes the entry point to <c>WebApplicationFactory</c> in the flow tests.</summary>
public partial class Program;
