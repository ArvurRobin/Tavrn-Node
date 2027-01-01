using System.Text.Json.Serialization;

namespace Tavrn.Node.Backups;

/// <summary>How backups store their settings and the list of deletions. Building generates the code for it.</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault)]
[JsonSerializable(typeof(BackupSettings))]
[JsonSerializable(typeof(BackupFailure))]
[JsonSerializable(typeof(List<Deletion>))]
internal sealed partial class BackupJson : JsonSerializerContext;
