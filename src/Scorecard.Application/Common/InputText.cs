using System.Text;

namespace Scorecard.Application.Common;

/// <summary>What typed text may hold: the sign-in's e-mail, names, and through <see cref="TypedText"/> every free-text field.</summary>
public static class InputText
{
    /// <summary>
    /// No control character inside the text: PostgreSQL refuses U+0000, and the others break a line or a
    /// screen that shows it. U+FFFE cannot be normalized. Spaces around the text are the caller's to trim.
    /// </summary>
    public static bool IsPrintable(string text) => !text.Any(c => char.IsControl(c) || c == '\uFFFE');

    /// <summary>
    /// Whether the database can keep the text at all: no U+0000 and no half of a surrogate pair. JSON
    /// cannot carry the second, an uploaded file can.
    /// </summary>
    public static bool IsStorable(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (char.IsSurrogatePair(text, i))
            {
                i++;
            }
            else if (text[i] == '\0' || char.IsSurrogate(text[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Characters that turn the direction of the text around them, so that it reads as something else than
    /// was typed: Unicode's Bidi_Control set.
    /// </summary>
    public static bool TurnsText(string text) =>
        text.Any(c => c is '\u061C' or '\u200E' or '\u200F' or (>= '\u202A' and <= '\u202E') or (>= '\u2066' and <= '\u2069'));

    /// <summary>At least one letter of any script that can be seen; the four Hangul fillers are letters without a shape.</summary>
    public static bool ShowsALetter(string text) =>
        text.EnumerateRunes().Any(r => Rune.IsLetter(r) && r.Value is not (0x115F or 0x1160 or 0x3164 or 0xFFA0));
}
