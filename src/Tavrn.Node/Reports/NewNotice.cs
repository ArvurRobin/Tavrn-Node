using Tavrn.Node.Servers;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Reports;

/// <summary>What someone should learn about a decision.</summary>
/// <param name="Kind">What was decided.</param>
/// <param name="Server">Where, or nothing.</param>
/// <param name="Place">The name of the channel, or nothing but an empty text.</param>
/// <param name="Text">The reason or the answer.</param>
internal sealed record NewNotice(NoticeKind Kind, ServerNumber? Server, string Place, string Text);
