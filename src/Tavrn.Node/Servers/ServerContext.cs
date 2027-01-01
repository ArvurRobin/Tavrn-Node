using Microsoft.Data.Sqlite;
using Tavrn.Node.Accounts;
using Tavrn.Node.ActionLogs;
using Tavrn.Node.Events;
using Tavrn.Node.Servers.Access;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Servers;

/// <summary>
/// A member who asks for something on a Server, and everything that answering needs. All of it was read at the same
/// moment, and belongs to this one Server.
/// </summary>
/// <param name="Connection">The connection of the change, or one that only reads.</param>
/// <param name="Row">The Server.</param>
/// <param name="Access">What the member may do.</param>
/// <param name="Services">The parts of the Node that keep something in memory.</param>
/// <param name="Time">The current time.</param>
internal sealed record ServerContext(
    SqliteConnection Connection,
    ServerRow Row,
    MemberAccess Access,
    ServerServices Services,
    DateTimeOffset Time)
{
    public ServerNumber Server => Row.Number;

    /// <summary>Learns when something changes that counts for permissions.</summary>
    public Permissions Permissions => Services.Permissions;

    public AccountId Account => Access.Account;

    /// <summary>The current time in milliseconds since 1970, UTC.</summary>
    public long Now => Time.ToUnixTimeMilliseconds();

    /// <summary>
    /// Ends the request with an error if the member does not have this permission on the whole Server.
    /// </summary>
    /// <param name="permission">What the request needs.</param>
    /// <param name="level">From <see cref="Protocol.PermissionLevels"/>.</param>
    public void Require(Permission permission, int level)
    {
        Require(Access.Can(permission, level, Time), ErrorCode.NotAllowed);
    }

    /// <summary>
    /// Ends the request with an error if the member cannot read the channel. It looks the same as if the channel did
    /// not exist.
    /// </summary>
    public void RequireReadable(long channel)
    {
        Require(Access.CanRead(channel), ErrorCode.NotFound);
    }

    /// <summary>Ends the request with an error if the member does not have this permission in a channel.</summary>
    /// <param name="channel">Which channel.</param>
    /// <param name="permission">What the request needs.</param>
    /// <param name="level">From <see cref="Protocol.PermissionLevels"/>.</param>
    public void RequireInChannel(long channel, Permission permission, int level)
    {
        Require(Access.CanInChannel(channel, permission, level, Time), ErrorCode.NotAllowed);
    }

    /// <summary>
    /// Counts a message for the limit of the Server, and ends the request with an error if there are too many.
    /// </summary>
    public void CountMessage()
    {
        long atOnce = SettingStore.Read(Connection, Server, ServerSetting.MessagesAtOnce).Value;
        long perSecond = SettingStore.Read(Connection, Server, ServerSetting.MessagesPerSecond).Value;
        TimeSpan wait = Services.Limits.Count(Server, atOnce, perSecond);
        if (wait > TimeSpan.Zero)
        {
            throw new RefusedException(ErrorCode.TryAgain, wait);
        }
    }

    /// <summary>Ends the request with an error if something is not as it has to be.</summary>
    public static void Require(bool condition, ErrorCode error)
    {
        if (!condition)
        {
            throw new RefusedException(error);
        }
    }

    /// <summary>
    /// Ends the request with an error if a change gives someone more than the member may do. What the change lowers
    /// does not matter.
    /// </summary>
    /// <param name="before">What someone could do until now.</param>
    /// <param name="after">What the same person can do after the change.</param>
    public void RequireOwnRights(AccessProfile before, AccessProfile after)
    {
        Require(Access.Profile.CanGive(before, after), ErrorCode.NotAllowed);
    }

    /// <summary>
    /// Ends the request with an error if the member could do more after it than before, for example because it removes
    /// a rule that limits the member.
    /// </summary>
    public void RequireNoOwnGain()
    {
        AccessProfile after = MemberActions.CreateProfile(this, ReadLayoutAgain(), Account);
        RequireOwnRights(Access.Profile, after);
    }

    /// <summary>
    /// Returns the roles, groups and channels as this change has left them so far. The normal check only learns about
    /// them at the end.
    /// </summary>
    public ServerLayout ReadLayoutAgain()
    {
        return LayoutStore.Read(Connection, Server);
    }

    /// <summary>Writes into the log of the Server what the member has done.</summary>
    public void Log(LoggedAction action, AccountId? account = null, string subject = "", string reason = "")
    {
        var entry = new ActionEntry(action, Account, Account: account, Subject: subject, Reason: reason);
        ActionLogStore.Add(Connection, Server, entry, Now);
    }

    /// <summary>Tells all members that something has changed.</summary>
    public void Announce(EventKind kind, long? item = null)
    {
        EventLog.AddForServer(Connection, kind, Server, item);
    }

    /// <summary>Must be called last by every action that changes what someone may do.</summary>
    public void FinishAccessChange()
    {
        Permissions.MarkChanged(Connection, Server);
        Announce(EventKind.AccessChanged);
    }
}
