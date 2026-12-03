using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Npgsql;

namespace MagicLink.PostgreSql;

/// <summary>
/// Keeps the ASP.NET Core Data Protection key ring in table <c>magiclink.data_protection_keys</c> of the store, so
/// every instance on the same database shares it and it outlives the host. <see cref="IXmlRepository"/> is
/// synchronous, so this runs synchronous commands on the store's own data source.
/// </summary>
internal sealed class DataProtectionKeyRepository(StoreDatabase database) : IXmlRepository
{
    /// <summary>The table, qualified with its schema, named in messages.</summary>
    internal const string Table = StoreDataSource.Schema + ".data_protection_keys";

    /// <summary>Every key element, in the order they were stored.</summary>
    public IReadOnlyCollection<XElement> GetAllElements()
    {
        using var connection = database.DataSource.OpenConnection();
        using var command = new NpgsqlCommand("SELECT xml FROM magiclink.data_protection_keys ORDER BY id", connection);
        using var reader = command.ExecuteReader();
        var elements = new List<XElement>();
        while (reader.Read())
        {
            elements.Add(XElement.Parse(reader.GetString(0)));
        }

        return elements;
    }

    /// <summary>Adds <paramref name="element"/>; the framework never changes or removes a stored key.</summary>
    public void StoreElement(XElement element, string friendlyName)
    {
        ArgumentNullException.ThrowIfNull(element);

        using var connection = database.DataSource.OpenConnection();
        using var command = new NpgsqlCommand(
            "INSERT INTO magiclink.data_protection_keys (friendly_name, xml) VALUES ($1, $2)", connection);
        command.Parameters.Add(new NpgsqlParameter<string?> { TypedValue = friendlyName });
        command.Parameters.Add(new NpgsqlParameter<string> { TypedValue = element.ToString(SaveOptions.DisableFormatting) });
        command.ExecuteNonQuery();
    }
}
