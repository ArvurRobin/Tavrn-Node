using Tavrn.Protocol;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Servers.Access;

/// <summary>
/// Works with lists of levels, one byte for each permission at the place of its number. This is the smallest form, and
/// reading a level from it needs no search.
/// </summary>
internal static class Levels
{
    /// <summary>In the rule of a channel: the permission follows the rest of the Server.</summary>
    public const byte NotSet = byte.MaxValue;

    /// <summary>What Admins may do.</summary>
    public static byte[] Highest { get; } = CreateHighest();

    /// <summary>Raises each level to the one in another list, where that is higher.</summary>
    public static void Raise(Span<byte> levels, ReadOnlySpan<byte> others)
    {
        for (int i = 0; i < levels.Length; i++)
        {
            levels[i] = Math.Max(levels[i], others[i]);
        }
    }

    /// <summary>Tells whether a change only gives away what its author has.</summary>
    /// <param name="before">The levels until now.</param>
    /// <param name="after">The new levels. What they lower does not matter.</param>
    /// <param name="own">The levels of the author.</param>
    public static bool CanGive(ReadOnlySpan<byte> before, ReadOnlySpan<byte> after, ReadOnlySpan<byte> own)
    {
        for (int i = 0; i < after.Length; i++)
        {
            if (after[i] > before[i] && after[i] > own[i])
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Returns the levels of a rule, with the lowest level for everything that it does not set.</summary>
    public static byte[] ReplaceNotSet(ReadOnlySpan<byte> rule)
    {
        byte[] levels = rule.ToArray();
        levels.AsSpan().Replace(NotSet, (byte)0);
        return levels;
    }

    /// <summary>Reads the levels from a request.</summary>
    /// <param name="entries">What the app has sent. Each permission can only appear once.</param>
    /// <param name="count">How many permissions there are, see <see cref="PermissionRules"/>.</param>
    /// <param name="missing">The level of permissions that do not appear.</param>
    /// <returns>Nothing if a permission or a level does not exist.</returns>
    public static byte[]? TryRead(IReadOnlyCollection<PermissionLevel> entries, int count, byte missing)
    {
        byte[] levels = new byte[count];
        levels.AsSpan(1).Fill(missing);
        var seen = new HashSet<Permission>(entries.Count);
        foreach (PermissionLevel entry in entries)
        {
            bool isKnown = entry.Permission > Permission.Unspecified && (int)entry.Permission < count;
            if (!isKnown
                || entry.Level > PermissionRules.GetHighestLevel(entry.Permission)
                || !seen.Add(entry.Permission))
            {
                return null;
            }

            levels[(int)entry.Permission] = (byte)entry.Level;
        }

        return levels;
    }

    /// <summary>Returns the levels for a message, without those that are not set.</summary>
    public static List<PermissionLevel> Describe(ReadOnlySpan<byte> levels)
    {
        var entries = new List<PermissionLevel>(levels.Length);
        for (int i = 1; i < levels.Length; i++)
        {
            if (levels[i] != NotSet)
            {
                entries.Add(new PermissionLevel { Permission = (Permission)i, Level = levels[i] });
            }
        }

        return entries;
    }

    private static byte[] CreateHighest()
    {
        byte[] levels = new byte[PermissionRules.Count];
        for (int i = 1; i < levels.Length; i++)
        {
            levels[i] = (byte)PermissionRules.GetHighestLevel((Permission)i);
        }

        return levels;
    }
}
