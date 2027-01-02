using Tavrn.Node.Accounts;

namespace Tavrn.Node.Chat;

/// <summary>What has to be known about a message before someone may do something with it.</summary>
/// <param name="Id">Rises with each message of the Node.</param>
/// <param name="Place">Where it is.</param>
/// <param name="Author">Who has written it.</param>
/// <param name="Text">What it says.</param>
/// <param name="IsPinned">Whether it is pinned.</param>
/// <param name="NeedsText">False if it also has files, a sticker or a GIF.</param>
internal sealed record MessageRow(
    long Id,
    Place Place,
    AccountId Author,
    string Text,
    bool IsPinned,
    bool NeedsText);
