using Tavrn.Node.Events;
using Tavrn.Node.Servers;
using Tavrn.Protocol;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Chat;

/// <summary>What members do with polls.</summary>
internal static class PollActions
{
    private const int FewestOptions = 2;
    private const int MostOptions = 10;
    private const int LongestOption = 100;
    private const int VotersPerPage = 200;
    private const uint LongestOpenSeconds = 365 * 24 * 60 * 60;

    /// <summary>Checks a poll that someone wants to send.</summary>
    /// <returns>The poll as it is going to be stored.</returns>
    public static Poll Check(ServerContext context, Place place, NewPoll entered)
    {
        context.RequireInChannel(
            place.Channel,
            Permission.ThreadsAndPolls,
            PermissionLevels.ThreadsAndPollsCreate);
        ServerContext.Require(
            entered.Options.Count is >= FewestOptions and <= MostOptions
                && entered.OpenSeconds <= LongestOpenSeconds,
            ErrorCode.InvalidRequest);
        var poll = new Poll { AllowsSeveral = entered.AllowsSeveral, ShowsVoters = entered.ShowsVoters };
        foreach (string option in entered.Options)
        {
            string? text = EnteredText.TidyName(option, LongestOption);
            ServerContext.Require(text is not null, ErrorCode.InvalidText);
            poll.Options.Add(new PollOption { Text = text });
        }

        if (entered.OpenSeconds > 0)
        {
            poll.EndsAtMs = (ulong)context.Time.AddSeconds(entered.OpenSeconds).ToUnixTimeMilliseconds();
        }

        return poll;
    }

    public static Reply Vote(ServerContext context, VoteRequest request)
    {
        MessageRow message = MessageActions.FindReadable(context, request.MessageId);
        context.RequireInChannel(
            message.Place.Channel,
            Permission.ThreadsAndPolls,
            PermissionLevels.ThreadsAndPollsTakePart);
        Poll poll = FindOpen(context, message);
        uint[] options = [.. request.Options.Distinct()];
        ServerContext.Require(
            Array.TrueForAll(options, option => option < poll.Options.Count)
                && (options.Length <= 1 || poll.AllowsSeveral),
            ErrorCode.InvalidRequest);

        PollStore.SetVotes(context.Connection, context.Server, message.Id, context.Account, options);
        ReactionActions.AnnounceMarks(context, message.Id);
        return new Reply();
    }

    public static Reply Close(ServerContext context, ClosePollRequest request)
    {
        MessageRow message = MessageActions.FindReadable(context, request.MessageId);
        bool isOwn = message.Author == context.Account;
        if (!isOwn)
        {
            context.RequireInChannel(
                message.Place.Channel,
                Permission.ModerateMessages,
                PermissionLevels.ModerateMessagesDelete);
        }

        FindOpen(context, message);
        PollStore.Close(context.Connection, context.Server, message.Id, context.Now);
        if (!isOwn)
        {
            context.Log(
                LoggedAction.PollClosed,
                message.Author,
                MessageActions.FindChannelName(context, message.Place.Channel));
        }

        context.Announce(EventKind.MessageChanged, message.Id);
        return new Reply();
    }

    /// <summary>Lists who has chosen an option, if the poll says from the beginning that everyone can see it.</summary>
    public static Reply ListVoters(ServerContext context, ListVotersRequest request)
    {
        MessageRow message = MessageActions.FindReadable(context, request.MessageId);
        Poll? poll = PollStore.Find(context.Connection, context.Server, message.Id);
        ServerContext.Require(poll is not null, ErrorCode.NotFound);
        ServerContext.Require(poll!.ShowsVoters, ErrorCode.NotAllowed);
        ServerContext.Require(request.Option < poll.Options.Count, ErrorCode.InvalidRequest);

        // One more than shown, which tells whether there are more.
        List<ulong> voters = PollStore.ListVoters(
            context.Connection,
            context.Server,
            message.Id,
            request.Option,
            (long)request.AfterAccountId,
            VotersPerPage + 1);
        var list = new AccountList
        {
            AccountIds = { voters.Take(VotersPerPage) },
            HasMore = voters.Count > VotersPerPage,
        };
        return new Reply { AccountList = list };
    }

    private static Poll FindOpen(ServerContext context, MessageRow message)
    {
        Poll? poll = PollStore.Find(context.Connection, context.Server, message.Id);
        ServerContext.Require(poll is not null, ErrorCode.NotFound);
        ServerContext.Require(poll!.EndsAtMs == 0 || poll.EndsAtMs > (ulong)context.Now, ErrorCode.PollClosed);
        return poll;
    }
}
