using System.Globalization;
using System.Text;

namespace Tavrn.Node.Chat;

/// <summary>Recognises Unicode emojis, so that nobody can hide words in a reaction.</summary>
internal static class Emoji
{
    // The longest ones are families and flags of regions, which consist of many parts.
    private const int LongestLength = 32;

    private const int KeyCap = 0x20E3;
    private const int Joiner = 0x200D;
    private const int PictureStyle = 0xFE0F;

    /// <summary>Tells whether the text is one emoji, and nothing else.</summary>
    public static bool IsAllowed(string text)
    {
        if (text.Length is 0 or > LongestLength || StringInfo.GetNextTextElementLength(text) != text.Length)
        {
            return false;
        }

        bool isKeyCap = text.EndsWith((char)KeyCap);
        bool hasPicture = isKeyCap;
        foreach (Rune part in text.EnumerateRunes())
        {
            if (IsPicture(part.Value))
            {
                hasPicture = true;
            }
            else if (!IsAddition(part.Value) && !(isKeyCap && IsOnKey(part.Value)))
            {
                return false;
            }
        }

        return hasPicture;
    }

    private static bool IsPicture(int value)
    {
        return value switch
        {
            // Nearly all emojis, with the letters of flags and the colours of skin.
            >= 0x1F000 and <= 0x1FAFF => true,

            // Arrows, signs and symbols that existed before emojis did.
            >= 0x2190 and <= 0x2BFF => true,
            0x00A9 or 0x00AE or 0x203C or 0x2049 or 0x2122 or 0x2139 => true,
            0x3030 or 0x303D or 0x3297 or 0x3299 => true,
            _ => false,
        };
    }

    /// <summary>Parts that only change or connect pictures. The last ones name the region of a flag.</summary>
    private static bool IsAddition(int value)
    {
        return value is Joiner or PictureStyle or KeyCap or (>= 0xE0020 and <= 0xE007F);
    }

    private static bool IsOnKey(int value)
    {
        return value is (>= '0' and <= '9') or '#' or '*';
    }
}
