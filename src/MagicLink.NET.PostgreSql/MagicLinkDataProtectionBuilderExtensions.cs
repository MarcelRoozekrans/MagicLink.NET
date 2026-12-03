using MagicLink.PostgreSql;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Microsoft.AspNetCore.DataProtection;

/// <summary>Keeps the ASP.NET Core Data Protection key ring in the MagicLink.NET PostgreSQL store.</summary>
public static class MagicLinkDataProtectionBuilderExtensions
{
    /// <summary>
    /// Keeps the Data Protection key ring in table <c>magiclink.data_protection_keys</c> of the MagicLink.NET PostgreSQL
    /// store, so every instance on the same database shares it and it survives a restart or a new container. MagicLink.NET
    /// protects its session cookie and the antiforgery tokens of its sign-in pages with Data Protection. It needs the
    /// store, which <c>UsePostgreSql</c> registers, and its migrations, which create the table.
    /// </summary>
    /// <param name="builder">The builder that <c>services.AddDataProtection()</c> returns.</param>
    /// <returns>The builder, for chaining.</returns>
    /// <remarks>
    /// <para>
    /// <c>AddMagicLink</c> leaves Data Protection to the app, since an app may already have a key ring of its own. An
    /// app that hosts MagicLink.NET opts in with
    /// <c>services.AddDataProtection().SetApplicationName("...").PersistKeysToMagicLinkStore()</c>, best followed by a
    /// key encryptor such as <c>ProtectKeysWithCertificate</c>: without one, the keys are stored unencrypted. Every
    /// instance that shares the key ring needs the same application name and the same way to decrypt the keys.
    /// </para>
    /// <para>
    /// When the host starts, after the store's migrations, it reads the table once and fails to start if the table does
    /// not exist, for example when <c>ApplyMigrationsOnStartup</c> is off and the scripts were not applied.
    /// </para>
    /// </remarks>
    public static IDataProtectionBuilder PersistKeysToMagicLinkStore(this IDataProtectionBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IConfigureOptions<KeyManagementOptions>, ConfigureKeyRepository>());
        builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, DataProtectionKeyCheck>());
        return builder;
    }

    /// <summary>The store's database, or an exception that says <c>UsePostgreSql</c> is missing.</summary>
    internal static StoreDatabase StoreOf(IServiceProvider services) =>
        services.GetService<StoreDatabase>() ?? throw new InvalidOperationException(
            "PersistKeysToMagicLinkStore keeps the Data Protection key ring in the MagicLink.NET PostgreSQL store, which is not registered: " +
            "call UsePostgreSql on OpenIddict's core builder as well.");

    /// <summary>Points the key manager at the store, or says that the store is missing.</summary>
    private sealed class ConfigureKeyRepository(IServiceProvider services) : IConfigureOptions<KeyManagementOptions>
    {
        public void Configure(KeyManagementOptions options)
        {
            options.XmlRepository = new DataProtectionKeyRepository(StoreOf(services));
        }
    }
}
