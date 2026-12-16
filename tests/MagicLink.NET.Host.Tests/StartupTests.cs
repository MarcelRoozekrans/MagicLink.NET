namespace MagicLink.Host.Tests;

// The container's host refuses to start while a setting is missing or wrong, and names each one as the environment
// variable that sets it, as MagicLink.NET does when hosted in an app (issue #12).
public sealed class StartupTests : IDisposable
{
    private const string UnusedStore = "Host=localhost;Database=unused";

    private readonly TestSetup _setup = new();

    public void Dispose() => _setup.Dispose();

    [Fact]
    public void Without_settings_the_host_names_every_one_it_needs()
    {
        var error = StartFailure(new Dictionary<string, string?>(StringComparer.Ordinal));

        Assert.Contains("MagicLink__Issuer", error, StringComparison.Ordinal);
        Assert.Contains("MagicLink__Store__ConnectionString", error, StringComparison.Ordinal);
        Assert.Contains("MagicLink__SigningCertificate__Path", error, StringComparison.Ordinal);
        Assert.Contains("MagicLink__EncryptionCertificate__Path", error, StringComparison.Ordinal);
        Assert.Contains("MagicLink__SignInFile__Path", error, StringComparison.Ordinal);
        Assert.Contains("MagicLink__SignInDatabase__ConnectionString", error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("MagicLink:Issuer", "signin.example.com", "MagicLink__Issuer")]
    [InlineData("MagicLink:Issuer", "http://signin.example.com/", "MagicLink__Issuer")]
    [InlineData("MagicLink:Issuer", "https://signin.example.com/?tenant=1", "MagicLink__Issuer")]
    [InlineData("MagicLink:SigningCertificate:Path", "/does/not/exist.pfx", "MagicLink__SigningCertificate__Path")]
    [InlineData("MagicLink:SigningCertificate:Password", "wrong", "MagicLink__SigningCertificate__Path")]
    [InlineData("MagicLink:EncryptionCertificate:Path", "/does/not/exist.pfx", "MagicLink__EncryptionCertificate__Path")]
    [InlineData("MagicLink:SignInDatabase:ConnectionString", "Host=localhost", "only one")]
    [InlineData("MagicLink:SignInDatabase:Query", "SELECT NULL", "only one")]
    [InlineData("MagicLink:Clients:0:ClientId", "", "MagicLink__Clients__0__ClientId")]
    [InlineData("MagicLink:Clients:0:RedirectUris:0", "/callback", "MagicLink__Clients__0__RedirectUris__0")]
    [InlineData("MagicLink:Clients:0:RedirectUris:0", "http://app.example/callback", "MagicLink__Clients__0__RedirectUris__0")]
    [InlineData("MagicLink:Clients:0:RedirectUris:0", "ftp://app.example/callback", "MagicLink__Clients__0__RedirectUris__0")]
    [InlineData("MagicLink:Clients:0:RedirectUris:0", "http://localhost/callback?iss=https://other.example/", "MagicLink__Clients__0__RedirectUris__0")]
    [InlineData("MagicLink:Clients:0:Scopes:0", "profile", "MagicLink__Clients__0__Scopes__0")]
    [InlineData("MagicLink:Clients:1:ClientId", TestSetup.PublicClient, "MagicLink__Clients__1__ClientId")]
    [InlineData("MagicLink:ForwardedHeaders:KnownProxies:0", "proxy.example", "MagicLink__ForwardedHeaders__KnownProxies__0")]
    [InlineData("MagicLink:ForwardedHeaders:KnownNetworks:0", "10.0.0.0", "MagicLink__ForwardedHeaders__KnownNetworks__0")]
    public void A_wrong_setting_stops_the_host_and_is_named(string key, string value, string named)
    {
        var settings = _setup.Settings(UnusedStore, smtpPort: 25);
        settings[key] = value;

        Assert.Contains(named, StartFailure(settings), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("MagicLink:Apis:0:Audience", "", "MagicLink__Apis__0__Audience")]
    [InlineData("MagicLink:Apis:0:Scopes:0", "has space", "MagicLink__Apis__0__Scopes__0")]
    [InlineData("MagicLink:Apis:0:Scopes:0", "openid", "MagicLink__Apis__0__Scopes__0")]
    [InlineData("MagicLink:Apis:0:Scopes:0", "email", "MagicLink__Apis__0__Scopes__0")]
    [InlineData("MagicLink:Apis:0:Scopes:0", "offline_access", "MagicLink__Apis__0__Scopes__0")]
    [InlineData("MagicLink:Apis:1:Audience", TestSetup.ApiAudience, "MagicLink__Apis__1__Audience")]
    [InlineData("MagicLink:Apis:1:Audience", "https://api.host-test.example", "MagicLink__Apis__1__Audience")]
    [InlineData("MagicLink:Apis:1:Audience", TestSetup.PublicClient, "MagicLink__Apis__1__Audience")]
    [InlineData("MagicLink:Apis:1:Audience", TestSetup.PublicClient + "/", "MagicLink__Apis__1__Audience")]
    [InlineData("MagicLink:Apis:1:Audience", "/", "not a valid audience")]
    [InlineData("MagicLink:Apis:1:Audience", TestSetup.ApiAudience + "/", "MagicLink__Apis__1__Audience")]
    [InlineData("MagicLink:Apis:1:Scopes:0", TestSetup.ApiScope, "MagicLink__Apis__1__Scopes__0")]
    [InlineData("MagicLink:Clients:2:Scopes:0", "unknown-api", "MagicLink__Clients__2__Scopes__0")]
    public void A_wrong_api_setting_stops_the_host_and_is_named(string key, string value, string named)
    {
        var settings = _setup.Settings(UnusedStore, smtpPort: 25);
        if (key.StartsWith("MagicLink:Apis:1:Audience", StringComparison.Ordinal) || key.StartsWith("MagicLink:Apis:1:Scopes", StringComparison.Ordinal))
        {
            settings["MagicLink:Apis:1:Audience"] = "https://second.example/";
            settings["MagicLink:Apis:1:Scopes:0"] = "second-api";
        }

        settings[key] = value;

        Assert.Contains(named, StartFailure(settings), StringComparison.Ordinal);
    }

    [Fact]
    public void An_audience_that_is_no_scope_token_stops_the_host_when_it_is_the_default_scope()
    {
        var settings = _setup.Settings(UnusedStore, smtpPort: 25);
        settings["MagicLink:Apis:1:Audience"] = "https://other.example/ with space";

        Assert.Contains("MagicLink__Apis__1__Audience", StartFailure(settings), StringComparison.Ordinal);
    }

    [Fact]
    public void A_refused_api_scope_does_not_make_clients_that_list_the_api_s_other_scopes_wrong()
    {
        var settings = _setup.Settings(UnusedStore, smtpPort: 25);
        settings["MagicLink:Apis:0:Scopes:1"] = "has space";

        var failure = StartFailure(settings);

        Assert.Contains("MagicLink__Apis__0__Scopes__1", failure, StringComparison.Ordinal);
        Assert.DoesNotContain("MagicLink__Clients__", failure, StringComparison.Ordinal);
    }

    [Fact]
    public void A_scope_repeated_within_one_api_stops_the_host()
    {
        var settings = _setup.Settings(UnusedStore, smtpPort: 25);
        settings["MagicLink:Apis:0:Scopes:1"] = settings["MagicLink:Apis:0:Scopes:0"];

        Assert.Contains("MagicLink__Apis__0__Scopes__1", StartFailure(settings), StringComparison.Ordinal);
    }

    [Fact]
    public void A_client_without_a_redirect_uri_stops_the_host()
    {
        var settings = _setup.Settings(UnusedStore, smtpPort: 25);
        settings.Remove("MagicLink:Clients:1:RedirectUris:0");

        Assert.Contains("MagicLink__Clients__1__RedirectUris", StartFailure(settings), StringComparison.Ordinal);
    }

    [Fact]
    public void A_certificate_without_its_private_key_stops_the_host()
    {
        var settings = _setup.Settings(UnusedStore, smtpPort: 25);
        var publicOnly = Path.Combine(_setup.DirectoryPath, "public-only.pfx");
        TestCertificates.WritePublicOnly(publicOnly);
        settings["MagicLink:SigningCertificate:Path"] = publicOnly;

        var error = StartFailure(settings);

        Assert.Contains("MagicLink__SigningCertificate__Path", error, StringComparison.Ordinal);
        Assert.Contains("private key", error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("-00:00:01")]
    [InlineData("00:00:11")]
    public void A_minimum_answer_time_out_of_range_stops_the_host_and_is_named(string value)
    {
        var settings = _setup.Settings(UnusedStore, smtpPort: 25);
        settings["MagicLink:MinimumAnswerTime"] = value;

        using var log = new ExceptionLog();
        using var factory = new HostFactory(settings, log);
        Assert.ThrowsAny<Exception>(() => factory.Services);

        // Checked by MagicLink.NET's own options validation when the server starts, as its other limits are. The cause
        // is read from the host's log, not from the exception above: on a failed start the app's RunAsync disposes the
        // host, and WebApplicationFactory may read the disposed host's services first and throw ObjectDisposedException.
        Assert.Contains(log.Exceptions, static exception => exception.ToString().Contains("MinimumAnswerTime", StringComparison.Ordinal));
    }

    private static string StartFailure(Dictionary<string, string?> settings)
    {
        using var factory = new HostFactory(settings);
        var error = Assert.Throws<InvalidOperationException>(() => factory.Services);
        return error.Message;
    }
}
