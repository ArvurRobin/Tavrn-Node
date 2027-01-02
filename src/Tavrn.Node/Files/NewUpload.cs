using Tavrn.Node.Accounts;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Files;

/// <summary>A file that someone announces.</summary>
/// <param name="Account">Who sends it. Nobody else can use the upload.</param>
/// <param name="Channel">The channel that it is for, or nothing.</param>
/// <param name="ItemKind">What it is going to be in the repository, if it is for no channel.</param>
/// <param name="Name">Already checked.</param>
/// <param name="Size">In bytes.</param>
internal sealed record NewUpload(AccountId Account, long? Channel, ItemKind ItemKind, string Name, long Size);
