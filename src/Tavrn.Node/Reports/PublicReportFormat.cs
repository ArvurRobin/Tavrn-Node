using System.Text.Json;
using System.Text.Json.Serialization;

namespace Tavrn.Node.Reports;

/// <summary>
/// How the public form and the Node talk to each other. The code for it is generated while building, which the native
/// program needs.
/// </summary>
[JsonSourceGenerationOptions(
    JsonSerializerDefaults.Web,
    // A request with a missing or empty part is refused while reading.
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(PublicReportState))]
[JsonSerializable(typeof(PublicReportRequest))]
[JsonSerializable(typeof(PublicReportResult))]
[JsonSerializable(typeof(PublicReportRefusal))]
internal sealed partial class PublicReportFormat : JsonSerializerContext;
