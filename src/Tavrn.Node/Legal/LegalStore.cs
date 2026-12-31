using Microsoft.Data.Sqlite;
using Tavrn.Node.Storage;

namespace Tavrn.Node.Legal;

/// <summary>Keeps the legal information in the settings of the Node.</summary>
internal static class LegalStore
{
    private const string OperatorName = "legal_operator_name";
    private const string PostalAddress = "legal_postal_address";
    private const string Email = "legal_email";
    private const string MorePrivacy = "legal_more_privacy";
    private const string Rules = "legal_rules";

    public static LegalInformation Read(SqliteConnection connection)
    {
        return new LegalInformation(
            ReadPart(OperatorName),
            ReadPart(PostalAddress),
            ReadPart(Email),
            ReadPart(MorePrivacy),
            ReadPart(Rules));

        string ReadPart(string key)
        {
            return NodeSettingsTable.Read(connection, key) ?? "";
        }
    }

    /// <returns>How many rows changed.</returns>
    public static int Write(SqliteConnection connection, LegalInformation information)
    {
        return NodeSettingsTable.Write(connection, OperatorName, information.OperatorName)
            + NodeSettingsTable.Write(connection, PostalAddress, information.PostalAddress)
            + NodeSettingsTable.Write(connection, Email, information.Email)
            + NodeSettingsTable.Write(connection, MorePrivacy, information.MorePrivacy)
            + NodeSettingsTable.Write(connection, Rules, information.Rules);
    }
}
