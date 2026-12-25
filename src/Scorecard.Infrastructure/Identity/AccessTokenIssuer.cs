using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Scorecard.Application.Identity;

namespace Scorecard.Infrastructure.Identity;

public static class ScorecardClaims
{
    public const string Tenant = "tid";
    public const string Role = "role";
    public const string Subject = "sub";

    /// <summary>A hash of the user's security stamp when the token was issued: it changes when the sessions end (spec 0010).</summary>
    public const string Session = "ses";

    /// <summary>The refresh token family, one sign-in, the token came from (B-39). An id, not a key: it opens nothing.</summary>
    public const string Family = "fam";
}

public sealed class AccessTokenIssuer(IOptions<JwtOptions> options, TimeProvider clock) : IAccessTokenIssuer
{
    public IssuedToken Issue(AuthenticatedUser user, Guid familyId)
    {
        var o = options.Value;
        var now = clock.GetUtcNow();
        var expires = now.Add(o.AccessTokenLifetime);
        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = o.Issuer,
            Audience = o.Audience,
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expires.UtcDateTime,
            Subject = new ClaimsIdentity(
            [
                new Claim(ScorecardClaims.Subject, user.UserId.ToString()),
                new Claim(ScorecardClaims.Tenant, user.TenantId.ToString()),
                new Claim(ScorecardClaims.Role, user.Role.ToString()),
                new Claim(ScorecardClaims.Session, SessionHash(user.SessionStamp)),
                new Claim(ScorecardClaims.Family, familyId.ToString()),
            ]),
            SigningCredentials = new SigningCredentials(SigningKey(o), SecurityAlgorithms.HmacSha256),
        });
        return new IssuedToken(token, expires);
    }

    /// <summary>128 bits of the stamp's SHA-256: the token's holder can read it, and must not learn the stamp.</summary>
    internal static string SessionHash(string stamp) =>
        Base64UrlEncoder.Encode(SHA256.HashData(Encoding.UTF8.GetBytes(stamp)).AsSpan(0, 16).ToArray());

    public static SymmetricSecurityKey SigningKey(JwtOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var bytes = Encoding.UTF8.GetBytes(options.SigningKey);
        return bytes.Length < 32
            ? throw new InvalidOperationException("Jwt:SigningKey must be at least 32 bytes.")
            : new SymmetricSecurityKey(bytes);
    }
}
