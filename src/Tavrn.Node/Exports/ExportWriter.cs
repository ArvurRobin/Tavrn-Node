using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Exports;

/// <summary>Turns rows of the database into JSON that people can read.</summary>
internal static class ExportWriter
{
    /// <summary>
    /// Keeps letters such as "ä" and emojis as they are. The result is a file and never part of a page.
    /// </summary>
    public static readonly JsonWriterOptions Options = new()
    {
        Indented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Writes the current row as an object. Empty values are left out.</summary>
    /// <param name="json">Where to write it.</param>
    /// <param name="reader">A query of <see cref="ExportSections"/>.</param>
    public static void WriteRow(Utf8JsonWriter json, SqliteDataReader reader)
    {
        json.WriteStartObject();

        // The first two columns only say how far the list has been read.
        for (int i = 2; i < reader.FieldCount; i++)
        {
            WriteValue(json, reader.GetName(i), reader.GetValue(i));
        }

        json.WriteEndObject();
    }

    /// <summary>SQLite stores times and yes or no as numbers, so the name tells them apart.</summary>
    private static void WriteValue(Utf8JsonWriter json, string name, object value)
    {
        switch (value)
        {
            case long time when name.EndsWith("At", StringComparison.Ordinal):
                json.WriteString(name, DateTimeOffset.FromUnixTimeMilliseconds(time));
                break;
            case long answer when name.StartsWith("is", StringComparison.Ordinal):
                json.WriteBoolean(name, answer != 0);
                break;
            case long action when name == "action":
                json.WriteString(name, ((LoggedAction)action).ToString());
                break;
            case long number:
                json.WriteNumber(name, number);
                break;
            case string text when text != "":
                json.WriteString(name, text);
                break;
        }
    }
}
