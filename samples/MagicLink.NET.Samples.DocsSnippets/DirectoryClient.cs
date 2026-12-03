namespace DocsSnippets;

/// <summary>Stands for whatever the source asks, in the own-source example.</summary>
public sealed class DirectoryClient
{
    /// <summary>Finds a person by address; here nobody.</summary>
    public Task<DirectoryPerson?> FindAsync(string email, CancellationToken cancellationToken) => Task.FromResult<DirectoryPerson?>(null);
}
