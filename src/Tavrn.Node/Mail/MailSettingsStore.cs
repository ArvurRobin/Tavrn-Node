using System.Globalization;
using Microsoft.Data.Sqlite;
using Tavrn.Node.Storage;

namespace Tavrn.Node.Mail;

/// <summary>Keeps the mail settings in the settings of the Node.</summary>
internal static class MailSettingsStore
{
    private const string Host = "mail_host";
    private const string Port = "mail_port";
    private const string Encryption = "mail_encryption";
    private const string Username = "mail_username";
    private const string Sender = "mail_sender";
    private const string NodeAddress = "mail_node_address";
    private const string SealedPassword = "mail_sealed_password";

    /// <summary>Returns the stored settings, or nothing if the Node sends no emails.</summary>
    public static MailSettings? Read(SqliteConnection connection)
    {
        string? host = NodeSettingsTable.Read(connection, Host);
        return host is null
            ? null
            : new MailSettings(
                host,
                int.Parse(ReadPart(Port), CultureInfo.InvariantCulture),
                Enum.Parse<MailEncryption>(ReadPart(Encryption)),
                ReadPart(Username),
                ReadPart(Sender),
                ReadPart(NodeAddress));

        string ReadPart(string key)
        {
            return NodeSettingsTable.Read(connection, key)!;
        }
    }

    public static void Write(SqliteConnection connection, MailSettings settings)
    {
        NodeSettingsTable.Write(connection, Host, settings.Host);
        NodeSettingsTable.Write(connection, Port, settings.Port.ToString(CultureInfo.InvariantCulture));
        NodeSettingsTable.Write(connection, Encryption, settings.Encryption.ToString());
        NodeSettingsTable.Write(connection, Username, settings.Username);
        NodeSettingsTable.Write(connection, Sender, settings.Sender);
        NodeSettingsTable.Write(connection, NodeAddress, settings.NodeAddress);
    }

    /// <summary>Returns the encrypted password, which is empty if the mail server needs no login.</summary>
    public static byte[] ReadSealedPassword(SqliteConnection connection)
    {
        return Convert.FromBase64String(NodeSettingsTable.Read(connection, SealedPassword) ?? "");
    }

    public static void WriteSealedPassword(SqliteConnection connection, byte[] sealedPassword)
    {
        NodeSettingsTable.Write(connection, SealedPassword, Convert.ToBase64String(sealedPassword));
    }

    /// <summary>Deletes all of it, also the password.</summary>
    /// <returns>How many entries were deleted.</returns>
    public static int Remove(SqliteConnection connection)
    {
        string[] keys = [Host, Port, Encryption, Username, Sender, NodeAddress, SealedPassword];
        return keys.Sum(key => NodeSettingsTable.Remove(connection, key));
    }
}
