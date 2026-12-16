using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OpenIddict.Server;

namespace MagicLink.Tests;

public sealed class ApiRegistrationTests
{
    private static HashSet<string> RegisteredScopes(IServiceCollection services)
    {
        using var provider = services.BuildServiceProvider();
        return [.. provider.GetRequiredService<IOptions<OpenIddictServerOptions>>().Value.Scopes.Where(static scope => !string.Equals(scope, "openid", StringComparison.Ordinal))];
    }

    [Fact]
    public void An_api_with_scopes_registers_each_scope_with_OpenIddict()
    {
        var services = new ServiceCollection().AddOptions().AddMagicLinkApi("https://api.test/", "api.read", "api.write");

        Assert.Equal(["api.read", "api.write"], RegisteredScopes(services).Order(StringComparer.Ordinal), StringComparer.Ordinal);
    }

    [Fact]
    public void An_api_without_scopes_gets_one_scope_named_after_its_audience()
    {
        var services = new ServiceCollection().AddOptions().AddMagicLinkApi("https://api.test/");

        Assert.Equal(["https://api.test/"], RegisteredScopes(services), StringComparer.Ordinal);
    }

    [Fact]
    public void An_api_without_an_audience_is_refused()
    {
        Assert.Throws<ArgumentException>(() => new ServiceCollection().AddMagicLinkApi(" ", "a"));
        Assert.Throws<ArgumentException>(() => new ServiceCollection().AddMagicLinkApi("", "a"));
    }

    [Theory]
    [InlineData("https://api.test", "https://api.test")]
    [InlineData("https://api.test", "https://api.test/")]
    [InlineData("https://api.test/", "https://api.test")]
    [InlineData("https://api.test/", "https://api.test//")]
    [InlineData("https://api.test//", "https://api.test/")]
    public void Two_apis_with_the_same_audience_or_one_differing_by_a_trailing_slash_are_refused(string first, string second)
    {
        var services = new ServiceCollection().AddMagicLinkApi(first, "one");

        Assert.Throws<ArgumentException>(() => services.AddMagicLinkApi(second, "two"));
    }

    [Theory]
    [InlineData("https://api.test", "https://api.test//")]
    [InlineData("https://api.test//", "https://api.test")]
    public void Audiences_differing_by_more_than_one_trailing_slash_are_both_accepted(string first, string second)
    {
        var services = new ServiceCollection().AddMagicLinkApi(first, "one");

        services.AddMagicLinkApi(second, "two");
    }

    [Theory]
    [InlineData("/")]
    [InlineData("//")]
    public void An_audience_of_only_slashes_is_refused_as_not_valid(string audience)
    {
        var ex = Assert.Throws<ArgumentException>(() => new ServiceCollection().AddMagicLinkApi(audience, "a"));

        Assert.Contains("not a valid audience", ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("has space")]
    [InlineData("quote\"")]
    [InlineData("back\\slash")]
    [InlineData("")]
    [InlineData("tab\t")]
    [InlineData("é")]
    public void A_scope_that_is_not_an_oauth_scope_token_is_refused(string scope)
    {
        Assert.Throws<ArgumentException>(() => new ServiceCollection().AddMagicLinkApi("https://api.test/", scope));
    }

    [Fact]
    public void A_default_scope_taken_from_an_audience_must_be_a_valid_scope_token()
    {
        Assert.Throws<ArgumentException>(() => new ServiceCollection().AddMagicLinkApi("urn:my api"));
    }

    [Fact]
    public void A_scope_used_by_two_apis_or_twice_by_one_is_refused()
    {
        var services = new ServiceCollection().AddMagicLinkApi("https://one.test/", "shared");

        Assert.Throws<ArgumentException>(() => services.AddMagicLinkApi("https://two.test/", "shared"));
        Assert.Throws<ArgumentException>(() => new ServiceCollection().AddMagicLinkApi("https://one.test/", "x", "x"));
    }

    [Theory]
    [InlineData("openid")]
    [InlineData("email")]
    [InlineData("offline_access")]
    public void A_scope_named_like_a_built_in_scope_is_refused(string scope)
    {
        Assert.Throws<ArgumentException>(() => new ServiceCollection().AddMagicLinkApi("https://api.test/", scope));
    }

    [Fact]
    public void A_refused_api_leaves_nothing_registered()
    {
        var services = new ServiceCollection().AddOptions();

        Assert.Throws<ArgumentException>(() => services.AddMagicLinkApi("https://api.test/", "good", "bad scope"));
        services.AddMagicLinkApi("https://api.test/", "good");

        Assert.Equal(["good"], RegisteredScopes(services), StringComparer.Ordinal);
    }

    [Fact]
    public void The_registry_is_a_singleton_that_maps_each_scope_to_its_audience_as_written()
    {
        var services = new ServiceCollection()
            .AddMagicLinkApi("https://one.test/", "one.read", "one.write")
            .AddMagicLinkApi("https://two.test/");
        using var provider = services.BuildServiceProvider();

        var registry = provider.GetRequiredService<ApiRegistry>();

        Assert.Same(registry, provider.GetRequiredService<ApiRegistry>());
        Assert.Equal("https://one.test/", registry.AudienceOf("one.read"));
        Assert.Equal("https://one.test/", registry.AudienceOf("one.write"));
        Assert.Equal("https://two.test/", registry.AudienceOf("https://two.test/"));
        Assert.Null(registry.AudienceOf("unknown"));
    }
}
