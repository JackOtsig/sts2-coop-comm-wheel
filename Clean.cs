using System.Globalization;
using System.Text;

namespace Sts2CommWheel;

/// <summary>
/// Text from other players is untrusted. Everything shown goes through here: no control or
/// invisible characters, no line breaks, at most <see cref="MaxLength"/> characters, and no
/// BBCode, because the game's speech bubble reads BBCode (a friend's "[img=...]" stays text).
/// </summary>
internal static class Clean
{
    /// <summary>On the wire and on screen. A player's own slot text is held to <see cref="SlotLength"/>; a check's
    /// result with four names can be longer.</summary>
    internal const int MaxLength = 100;
    internal const int SlotLength = 60;
    /// <summary>However the letters are made up, the text is never longer than this in UTF-16.</summary>
    internal const int MaxChars = 400;

    // Characters that look like nothing: fillers that would make a blank bubble.
    private static readonly HashSet<int> Blank = [0x115F, 0x1160, 0x3164, 0xFFA0, 0x2800, 0x180E];

    /// <summary>One line of plain text, cut to <see cref="MaxLength"/> letters (an emoji counts as one).</summary>
    internal static string Text(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var sb = new StringBuilder(text.Length);
        bool space = false;
        int marks = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            var category = Rune.GetUnicodeCategory(rune);
            if (rune.Value == 0xA0)
            {
                if (space) { sb.Append(' '); space = false; }
                if (sb.Length > 0) sb.Append('\u00A0');
                continue;
            }
            if (Rune.IsWhiteSpace(rune))
            {
                space = sb.Length > 0;
                continue;
            }
            if (category == UnicodeCategory.Control || Blank.Contains(rune.Value)) continue;
            // At most two accents on a letter: stacks of them draw far outside the bubble.
            if (category is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark or UnicodeCategory.SpacingCombiningMark)
            {
                if (sb.Length == 0 || ++marks > 2) continue;
            }
            else marks = 0;
            // Format characters (zero-width, direction overrides) except the joiner emoji need.
            if (category == UnicodeCategory.Format && rune.Value != 0x200D) continue;
            if (category is UnicodeCategory.PrivateUse or UnicodeCategory.Surrogate or UnicodeCategory.OtherNotAssigned) continue;
            if (space) { sb.Append(' '); space = false; }
            sb.Append(rune.ToString());
        }
        return Cut(sb.ToString(), MaxLength);
    }

    /// <summary>Letters as a player counts them: an emoji or a letter with its accents is one.</summary>
    internal static int Letters(string text) => new StringInfo(text).LengthInTextElements;

    /// <summary>The first <paramref name="letters"/> letters, never splitting an emoji or an accent.</summary>
    internal static string Cut(string text, int letters)
    {
        var e = StringInfo.GetTextElementEnumerator(text);
        int n = 0, end = 0;
        while (e.MoveNext())
        {
            int next = e.ElementIndex + ((string)e.Current).Length;
            if (n++ == letters || next > MaxChars || System.Text.Encoding.UTF8.GetByteCount(text.AsSpan(0, next)) > global::Sts2CommWheel.Text.MaxBytes - 24)
                return text[..end].TrimEnd();
            end = next;
        }
        return text;
    }

    /// <summary>For a RichTextLabel: square brackets shown as themselves, so nothing is read as a tag.</summary>
    internal static string ForBbcode(string text)
    {
        var sb = new StringBuilder(text.Length + 8);
        foreach (char c in text)
            sb.Append(c switch { '[' => "[lb]", ']' => "[rb]", _ => c.ToString() });
        return sb.ToString();
    }
}
