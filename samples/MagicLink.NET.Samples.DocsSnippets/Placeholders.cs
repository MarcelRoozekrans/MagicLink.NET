using System.Security.Cryptography.X509Certificates;

namespace DocsSnippets;

/// <summary>
/// What the getting-started example takes from the app around it, under the names the page uses. The examples only
/// have to compile; nothing here runs.
/// </summary>
internal static class Placeholders
{
    public static X509Certificate2 signing => throw new NotSupportedException("Stands for the app's signing certificate.");

    public static X509Certificate2 encryption => throw new NotSupportedException("Stands for the app's encryption certificate.");

    public static string storeConnectionString => throw new NotSupportedException("Stands for the store's connection string.");
}
