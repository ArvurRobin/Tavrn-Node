using Tavrn.Protocol.Messages;
using Thread = Tavrn.Protocol.Messages.Thread;

namespace Tavrn.TestClient;

/// <summary>Writes messages, and everything that belongs to them, in a way that people can read.</summary>
internal static class ChatAnswers
{
    public static void Show(Reply reply)
    {
        switch (reply.ContentCase)
        {
            case Reply.ContentOneofCase.CreatedId:
                Console.WriteLine($"Done, number {reply.CreatedId}.");
                break;

            case Reply.ContentOneofCase.MessagePage:
                Answers.ShowAll(reply.MessagePage.Messages, Describe);
                break;

            case Reply.ContentOneofCase.AccountList:
                Answers.ShowAll(reply.AccountList.AccountIds, one => $"Account {one}");
                break;

            case Reply.ContentOneofCase.ThreadList:
                Answers.ShowAll(reply.ThreadList.Threads, Describe);
                break;

            case Reply.ContentOneofCase.PostList:
                Answers.ShowAll(
                    reply.PostList.Posts,
                    one => $"Post {one.Thread.ThreadId} \"{one.Thread.Name}\"{DescribeTags(one.Thread)}\n  "
                        + Describe(one.FirstMessage));
                break;

            case Reply.ContentOneofCase.UnreadList:
                Answers.ShowAll(
                    reply.UnreadList.Places,
                    one => $"Channel {one.ChannelId}, thread {one.ThreadId}: up to #{one.NewestMessageId}, "
                        + $"{one.Mentions} mentions");
                break;

            case Reply.ContentOneofCase.ReportList:
                Answers.ShowAll(
                    reply.ReportList.Reports,
                    one => $"Report {one.ReportId} ({one.Reason}) about {Describe(one.Message)}");
                break;

            case Reply.ContentOneofCase.NoticeList:
                Answers.ShowAll(
                    reply.NoticeList.Notices,
                    one => $"Notice {one.NoticeId}: {one.Kind} in {one.Place}: {one.Text}");
                break;

            case Reply.ContentOneofCase.ItemList:
                Answers.ShowAll(reply.ItemList.Items, Describe);
                break;

            default:
                Answers.Show(reply);
                break;
        }
    }

    public static string Describe(Message message)
    {
        if (message.IsDeleted)
        {
            return $"#{message.MessageId} (deleted)";
        }

        var time = DateTimeOffset.FromUnixTimeMilliseconds((long)message.SentAtMs);
        string author = message.AuthorName == "" ? "Deleted user" : message.AuthorName;
        string reply = message.ReplyToId == 0 ? "" : $" (reply to #{message.ReplyToId})";
        string edited = message.EditedAtMs == 0 ? "" : " (edited)";
        string pinned = message.IsPinned ? " (pinned)" : "";
        string thread = message.StartedThreadId == 0 ? "" : $" (thread {message.StartedThreadId})";
        string reactions = string.Concat(message.Reactions.Select(one => $" {one.Emoji}{one.Count}"));
        string poll = message.Poll is null
            ? ""
            : string.Concat(message.Poll.Options.Select((one, i) => $"\n    {i}: {one.Text} ({one.Votes})"));
        string files = string.Concat(
            message.Attachments.Select(one => $"\n    file {one.FileId}: {one.Name} ({one.Size} bytes)"));
        string item = message.Item is null
            ? ""
            : message.Item.Item is null ? " [deleted sticker]" : $" [{Describe(message.Item.Item)}]";
        return $"#{message.MessageId} {time.LocalDateTime:g} {author}{reply}: {message.Text}"
            + $"{edited}{pinned}{item}{thread}{reactions}{poll}{files}";
    }

    public static string Describe(RepositoryItem item)
    {
        string origin = item.IsForeign ? ", from another Server" : "";
        string hidden = item.IsHidden ? ", hidden" : "";
        return $"{item.Kind} {item.ItemId} \"{item.Name}\"{origin}{hidden}";
    }

    private static string DescribeTags(Thread post)
    {
        return post.TagIds.Count == 0 ? "" : $" (tags {string.Join(", ", post.TagIds)})";
    }

    public static string Describe(Thread thread)
    {
        return $"Thread {thread.ThreadId} \"{thread.Name}\", started from #{thread.MessageId}";
    }
}
