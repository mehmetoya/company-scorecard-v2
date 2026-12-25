namespace Scorecard.Application.Common;

/// <summary>What every text typed by an anonymous visitor has to pass: the sign-in's e-mail and the approver's name.</summary>
public static class InputText
{
    /// <summary>
    /// No control character inside the text: PostgreSQL refuses U+0000, and the others break a line or a
    /// screen that shows it. U+FFFE cannot be normalized. Spaces around the text are the caller's to trim.
    /// </summary>
    public static bool IsPrintable(string text) => !text.Any(c => char.IsControl(c) || c == '\uFFFE');
}
