using System.Net;
using System.Xml.Linq;
using MagicLink.Host.Tests.Mail;
using MagicLink.PostgreSql.Tests;
using MagicLink.Tests.Mail;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MagicLink.Host.Tests;

// docs/specs/magiclink-net-deliver-as-a-nuget-package-and-a-container-image.md, criterion 4: the container keeps its
// Data Protection key ring in the store, encrypted with its encryption certificate, so sessions and open sign-in pages
// survive a recreate and work across instances on the same database (issue #75). In-process only: each test starts and
// stops hosts of its own.
public sealed class DataProtectionTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>, IAsyncDisposable
{
    private readonly TestSetup _setup = new();
    private readonly FakeSmtpServer _smtp = new();
    private readonly List<HostFactory> _hosts = [];

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public async ValueTask DisposeAsync()
    {
        foreach (var host in _hosts)
        {
            await host.DisposeAsync();
        }

        await _smtp.DisposeAsync();
        _setup.Dispose();
    }

    [Fact]
    public async Task The_key_ring_is_kept_in_the_store_encrypted_with_the_certificate()
    {
        var host = Start(_setup.Settings(database.ConnectionString, _smtp.Port));
        using var client = host.CreateHttpsClient();
        using var page = await new TestBrowser(client).NavigateAsync(AuthorizeUri());
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);

        var keys = await ReadKeysAsync(database.ConnectionString);

        Assert.NotEmpty(keys);
        Assert.All(keys, static xml =>
        {
            Assert.Contains("<EncryptedData", xml, StringComparison.Ordinal);
            Assert.Contains("EncryptedXmlDecryptor", xml, StringComparison.Ordinal);
            Assert.DoesNotContain("<masterKey", xml, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task Open_forms_and_the_session_survive_a_restart_and_work_across_two_hosts()
    {
        var settings = _setup.Settings(database.ConnectionString, _smtp.Port);
        var mailbox = new SmtpTestMailbox(_smtp);

        // The email form opens on the first host, which then stops, as a recreated container does.
        var first = Start(settings);
        using var firstClient = first.CreateHttpsClient();
        var browser = new TestBrowser(firstClient);
        using var emailForm = await browser.NavigateAsync(AuthorizeUri());
        Assert.Equal(HttpStatusCode.OK, emailForm.StatusCode);
        await emailForm.Content.LoadIntoBufferAsync(Cancel);
        await StopAsync(first);

        // The form goes to the next host, whose antiforgery check reads the key from the store.
        var second = Start(settings);
        using var secondClient = second.CreateHttpsClient();
        browser.SwitchTo(secondClient);
        var sentBefore = (await mailbox.ReadAsync(TestSetup.Person)).Count;
        using (var sent = await browser.SubmitFormAsync(emailForm, ("email", TestSetup.Person)))
        {
            Assert.Equal(HttpStatusCode.SeeOther, sent.StatusCode);
        }

        var code = await mailbox.WaitForCodeAsync(TestSetup.Person, sentBefore);
        using var codeForm = await browser.NavigateAsync("/signin/code");
        Assert.Equal(HttpStatusCode.OK, codeForm.StatusCode);

        // The code form of the second host goes to a third that runs at the same time, which sets the session cookie.
        var third = Start(settings);
        using var thirdClient = third.CreateHttpsClient();
        browser.SwitchTo(thirdClient);
        using var confirmed = await browser.SubmitFormAsync(codeForm, ("code", code));
        Assert.Equal(HttpStatusCode.Redirect, confirmed.StatusCode);

        // The second host reads that session cookie: the authorization request goes straight back to the client.
        browser.SwitchTo(secondClient);
        using var authorized = await browser.NavigateAsync(TestBrowser.PathOf(confirmed.Headers.Location!));
        Assert.Equal(HttpStatusCode.Redirect, authorized.StatusCode);
        Assert.StartsWith(TestSetup.RedirectUri, authorized.Headers.Location!.AbsoluteUri, StringComparison.Ordinal);
        Assert.NotEmpty(QueryHelpers.ParseQuery(authorized.Headers.Location.Query)["code"].ToString());

        // Both hosts know only the keys in the store, not a key ring of their own on disk.
        var stored = (await ReadKeysAsync(database.ConnectionString)).Select(static xml => (Guid)XElement.Parse(xml).Attribute("id")!).ToHashSet();
        Assert.NotEmpty(stored);
        Assert.All([second, third], host => Assert.All(
            host.Services.GetRequiredService<IKeyManager>().GetAllKeys(),
            key => Assert.Contains(key.KeyId, stored)));
    }

    [Fact]
    public async Task Without_the_key_table_and_with_migrations_off_the_host_does_not_start_and_names_the_setting()
    {
        // A database that has the store of an earlier version: every table but the key ring's.
        var earlier = new PostgresDatabase();
        await earlier.InitializeAsync();
        try
        {
            var settings = _setup.Settings(earlier.ConnectionString, _smtp.Port);
            await StopAsync(Start(settings));
            await ExecuteAsync(earlier.ConnectionString,
                "DROP TABLE magiclink.data_protection_keys; " +
                "DELETE FROM magiclink.__zaorm_migrations WHERE version = (SELECT max(version) FROM magiclink.__zaorm_migrations WHERE source = 'MagicLink.NET.PostgreSql')");

            settings["MagicLink:Store:ApplyMigrationsOnStartup"] = "false";
            await using var host = new HostFactory(settings);
            var error = Assert.Throws<InvalidOperationException>(() => host.Services);

            Assert.Contains("magiclink.data_protection_keys", error.Message, StringComparison.Ordinal);
            Assert.Contains("MagicLink__Store__ApplyMigrationsOnStartup", error.Message, StringComparison.Ordinal);
        }
        finally
        {
            await earlier.DisposeAsync();
        }
    }

    private HostFactory Start(Dictionary<string, string?> settings)
    {
        var host = new HostFactory(settings);
        _hosts.Add(host);
        _ = host.Services;
        return host;
    }

    private async Task StopAsync(HostFactory host)
    {
        _hosts.Remove(host);
        await host.DisposeAsync();
    }

    private static string AuthorizeUri() => QueryHelpers.AddQueryString("/connect/authorize", new Dictionary<string, string?>(StringComparer.Ordinal)
    {
        ["client_id"] = TestSetup.PublicClient,
        ["response_type"] = "code",
        ["redirect_uri"] = TestSetup.RedirectUri,
        ["scope"] = "openid",
        ["code_challenge"] = "E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM",
        ["code_challenge_method"] = "S256",
        ["state"] = "host-state",
    });

    private static async Task<List<string>> ReadKeysAsync(string connectionString)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(Cancel);
        await using var command = new NpgsqlCommand("SELECT xml FROM magiclink.data_protection_keys ORDER BY id", connection);
        await using var reader = await command.ExecuteReaderAsync(Cancel);
        var keys = new List<string>();
        while (await reader.ReadAsync(Cancel))
        {
            keys.Add(reader.GetString(0));
        }

        return keys;
    }

    private static async Task ExecuteAsync(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(Cancel);
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(Cancel);
    }
}
