namespace DocsSnippets;

/// <summary>A person as <see cref="DirectoryClient"/> returns them.</summary>
/// <param name="Groups">The person's groups.</param>
public sealed record DirectoryPerson(IReadOnlyList<string> Groups);
