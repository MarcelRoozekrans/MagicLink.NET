---
id: who-may-sign-in
title: Who may sign in
sidebar_position: 4
description: Decide who may sign in, and with which groups, from a file in git, a read-only database query on PostgreSQL or SQL Server, or your own ISignInSource; the groups go into the groups claim.
---

# Who may sign in

MagicLink.NET asks a source whether an email address may sign in, and with which groups. It does not keep a list of
people itself, and a source never creates or changes people. MagicLink.NET does not start without a source.

There are three kinds:

* a [file kept in git](#a-file-in-git);
* a [read-only query on an existing database](#a-database-query), PostgreSQL or SQL Server;
* [your own source](#your-own-source), such as one that asks an API or LDAP.

There is one source at a time: the one registered last replaces any registered before it. The container image takes
the file or a PostgreSQL query from its settings.

The source is asked each time MagicLink.NET issues tokens for a person: at every authorization, every refresh and
every device approval. A change in the source applies at the next sign-in to an application, once MagicLink.NET sees
it: the database source runs its query on every look-up, while the file source rereads the file only when its
size or last-write time changes. A person taken out of the source gets no new tokens, and a person moved to other
groups gets tokens with the new groups.

Addresses reach the source normalized: trimmed and in lower case.

## A file in git

<!-- snippet: WhoMaySignIn_File -->
```cs
builder.Services.AddMagicLinkSignInFile(options => options.Path = "people.json");
```
<!-- endSnippet -->

In the container image, set `MagicLink__SignInFile__Path`. A relative path is taken from the working directory.

The file is JSON, with comments and trailing commas allowed. Each person has an email address and, optionally, groups.
An address that is not listed may not sign in.

```json
{
  "people": [
    { "email": "ann@example.com", "groups": ["admins", "developers"] },
    { "email": "bob@example.com" }
  ]
}
```

MagicLink.NET reads the file from a path; it does not fetch it from a git repository itself. Point it at a checkout of
the repository, or at a file mounted from it, such as a Kubernetes ConfigMap that a GitOps tool keeps up to date.

MagicLink.NET reads the file again when its size or last-write time changes, for example when a new commit is
checked out, so a change applies without a restart. Until one of them changes it answers from the list it read last.
When you replace the file, make sure its size or last-write time changes: a copy that keeps the old timestamp, of a
file with the same size, is not noticed. It does not start while the file cannot be read or is wrong. While a changed file
cannot be read, nobody can sign in, and the reason is logged.

## A database query

<!-- snippet: WhoMaySignIn_Database -->
```cs
builder.Services.AddMagicLinkSignInDatabase(NpgsqlFactory.Instance, options =>
{
    options.ConnectionString = peopleConnectionString;
    options.Query = """
        SELECT m.group_name
        FROM people p LEFT JOIN memberships m ON m.person_id = p.id
        WHERE lower(p.email) = @email
        """;
});
```
<!-- endSnippet -->

The first argument is the database's ADO.NET provider: `NpgsqlFactory.Instance` for PostgreSQL, or
`SqlClientFactory.Instance` for SQL Server. In the container image, set `MagicLink__SignInDatabase__ConnectionString`
and `MagicLink__SignInDatabase__Query`; the container reads PostgreSQL only.

The query gets the email address as the parameter `@email`, trimmed and in lower case. It returns one text column, a
row per group of that person:

* a row whose group is `NULL` lets the person sign in without that group;
* no row at all means the address may not sign in.

A person without groups therefore needs one row with `NULL`, which a left join gives, as in the example.

### Read-only

Give MagicLink.NET an account that may only read. MagicLink.NET never writes to this database, and the account's
permissions are what keep a mistaken query from changing it. Each look-up also runs the query in a transaction that is
always rolled back. That cleans up after a query that writes by mistake, but cannot undo everything, such as a `COMMIT`
in the query itself or a sequence it advances.

The query must return one result. An error in any of its statements keeps everyone out.

### The start check

At startup MagicLink.NET runs the query once with a made-up address. It refuses to start, and says why, when the query:

* fails, for example through a syntax error or a missing column;
* returns other than one text column, or more than one result;
* lets the made-up address in. Such a query ignores `@email` and would let anyone sign in.

This database is separate from the store that holds MagicLink.NET's own data.

## Your own source

Implement `ISignInSource` and register it:

<!-- snippet: WhoMaySignIn_Source -->
```cs
public sealed class DirectorySignInSource(DirectoryClient directory) : ISignInSource
{
    public async ValueTask<SignInAccess> LookUpAsync(string email, CancellationToken cancellationToken)
    {
        var person = await directory.FindAsync(email, cancellationToken);
        return person is null ? SignInAccess.Refused : SignInAccess.Allowed(person.Groups);
    }
}
```
<!-- endSnippet -->

Register it:

<!-- snippet: WhoMaySignIn_RegisterSource -->
```cs
builder.Services.AddMagicLinkSignInSource<DirectorySignInSource>();
```
<!-- endSnippet -->

`DirectoryClient` stands for whatever your source asks. The source is created once for the whole process.

* Return `SignInAccess.Refused` for an address the source does not know.
* Return `SignInAccess.Allowed(groups)` for an address that may sign in. A group listed twice counts once, and an empty
  or blank group name is refused with an exception.
* **Throw when the source cannot answer**, so that nobody signs in on a guess.
* **Answer known and unknown addresses about as fast**, well within `MinimumAnswerTime`, 500 ms by default. The sign-in
  page waits that long for every address, which hides a look-up that finishes within it. A slower look-up shows in the
  time to answer and is logged as a warning, not hidden, so give the source's own calls a timeout. See
  [the same time to answer](sign-in-security.md#the-same-time-to-answer).

## The groups claim

The groups the source returns go into the `groups` claim of the access token and the identity token, as a JSON list,
also when there is only one group. They go out with every sign-in, whatever scopes the application asked for, so
applications can take teams and roles from them as from any other identity provider. User info returns them too.

The subject of the tokens is the normalized email address: the source knows people only by their address, so the
address is the one stable identifier there is. The `email` and `email_verified` claims go out only with the `email`
scope; `email_verified` is always `true`, since the person proved the address.

## Checking an address

The `check-sign-in` command shows whether an address may sign in and with which groups, as the source in use answers
for a real sign-in, without sending an email:

```bash
docker run --rm --env-file magiclink.env \
  -v "$PWD/certs:/certs:ro" \
  -v "$PWD/people.json:/config/people.json:ro" \
  magiclink-net check-sign-in ann@example.com
```

```text
ann@example.com may sign in.
Groups: admins, developers
```

It needs the same settings as the server, and each file they name, such as the certificates and the sign-in file,
must exist inside the container; [Running the container image](container-image.md#checking-who-may-sign-in) shows
the env file and the mounts. It first runs the start check of the source, so it refuses what MagicLink.NET would refuse
to start with. It exits with `0` when the address may sign in, `1` when it may not, and `2`
when that cannot be told. An app that hosts MagicLink.NET can run the same command; see
[Hosting](hosting.md#checking-who-may-sign-in).

## Further reading

* [ADR-014: Look up who may sign in, and their groups, through a pluggable source](https://github.com/MarcelRoozekrans/MagicLink.NET/blob/main/docs/adr/0014-look-up-who-may-sign-in-and-their-groups-through-a-pluggable-source.md)
* [Spec: Decide who may sign in and with which groups](https://github.com/MarcelRoozekrans/MagicLink.NET/blob/main/docs/specs/magiclink-net-decide-who-may-sign-in-and-with-which-groups.md)
