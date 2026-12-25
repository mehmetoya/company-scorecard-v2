using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace Scorecard.Domain.Quotes;

/// <summary>
/// The secret of a customer's approval link (spec 0009, R-1): 256 random bits as base64url. Only
/// <see cref="Hash"/> is ever stored; <see cref="ToString"/> gives a fixed text, so a message that
/// carries the key cannot put it in a log or a trace (R-7).
/// </summary>
public sealed class QuoteLinkKey
{
    private const int Bytes = 32;
    private const int Length = 43;

    private QuoteLinkKey(string value) => Value = value;

    public string Value { get; }

    public string Hash => Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(Value)));

    public static QuoteLinkKey Create() => new(Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(Bytes)));

    /// <summary>Null when the text cannot be a key at all; whether a link has it is the database's answer.</summary>
    public static QuoteLinkKey? Parse(string? text) =>
        text is { Length: Length } && text.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_') ? new QuoteLinkKey(text) : null;

    public override string ToString() => "[quote link key]";
}
