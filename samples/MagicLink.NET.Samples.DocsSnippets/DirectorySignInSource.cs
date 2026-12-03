using MagicLink;

namespace DocsSnippets;

#region WhoMaySignIn_Source
public sealed class DirectorySignInSource(DirectoryClient directory) : ISignInSource
{
    public async ValueTask<SignInAccess> LookUpAsync(string email, CancellationToken cancellationToken)
    {
        var person = await directory.FindAsync(email, cancellationToken);
        return person is null ? SignInAccess.Refused : SignInAccess.Allowed(person.Groups);
    }
}
#endregion
