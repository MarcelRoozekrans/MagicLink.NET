using Npgsql;

namespace DocsSnippets;

/// <summary>The examples of docs/who-may-sign-in.md.</summary>
internal static class WhoMaySignIn
{
    public static void File(WebApplicationBuilder builder)
    {
        #region WhoMaySignIn_File
        builder.Services.AddMagicLinkSignInFile(options => options.Path = "people.json");
        #endregion
    }

    public static void Database(WebApplicationBuilder builder, string peopleConnectionString)
    {
        #region WhoMaySignIn_Database
        builder.Services.AddMagicLinkSignInDatabase(NpgsqlFactory.Instance, options =>
        {
            options.ConnectionString = peopleConnectionString;
            options.Query = """
                SELECT m.group_name
                FROM people p LEFT JOIN memberships m ON m.person_id = p.id
                WHERE lower(p.email) = @email
                """;
        });
        #endregion
    }

    public static void RegisterSource(WebApplicationBuilder builder)
    {
        #region WhoMaySignIn_RegisterSource
        builder.Services.AddMagicLinkSignInSource<DirectorySignInSource>();
        #endregion
    }
}
