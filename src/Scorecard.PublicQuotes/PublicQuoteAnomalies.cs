using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Scorecard.PublicQuotes;

internal enum PublicAnomaly
{
    InvalidLink,
    LimitReached,
}

/// <summary>
/// Security events of the public endpoints (B-34, docs/security.md): a refused key and a reached limit.
/// Anyone can cause them, so they are not written per request: the first in a window is, for each kind
/// and address, with the number held back since the last one. The key is never part of it.
/// </summary>
internal sealed partial class PublicQuoteAnomalies(ILogger<PublicQuoteAnomalies> logger, IOptions<PublicQuoteOptions> options, TimeProvider clock)
{
    /// <summary>Bounds the memory and the log when the requests come from ever new addresses.</summary>
    private const int MaxAddresses = 1_000;
    private const string Other = "other";

    private readonly Lock gate = new();
    private readonly Dictionary<(PublicAnomaly Kind, string Client), Seen> seen = [];

    /// <summary>Reads the answer the endpoint or the rate limiter gave; the client gets it unchanged.</summary>
    public void Observe(HttpContext http)
    {
        PublicAnomaly? kind = http.Response.StatusCode switch
        {
            StatusCodes.Status404NotFound => PublicAnomaly.InvalidLink,
            StatusCodes.Status429TooManyRequests => PublicAnomaly.LimitReached,
            _ => null,
        };
        if (kind is { } found && Take(found, ClientAddress.Partition(http.Connection.RemoteIpAddress)) is var (client, count) && count > 0)
        {
            Log(logger, found, client, count, clock.GetUtcNow());
        }
    }

    /// <summary>The count to write now, or 0 when this one is held back.</summary>
    private (string Client, int Count) Take(PublicAnomaly kind, string client)
    {
        lock (gate)
        {
            var now = clock.GetTimestamp();
            if (!seen.ContainsKey((kind, client)) && seen.Count >= MaxAddresses)
            {
                DropEnded(now);
                client = seen.Count >= MaxAddresses ? Other : client;
            }

            var key = (kind, client);
            if (seen.TryGetValue(key, out var last) && clock.GetElapsedTime(last.At, now) < options.Value.IpWindow)
            {
                seen[key] = last with { HeldBack = last.HeldBack + 1 };
                return (client, 0);
            }

            seen[key] = new Seen(now, 0);
            return (client, last.HeldBack + 1);
        }
    }

    private void DropEnded(long now)
    {
        foreach (var key in seen.Where(s => clock.GetElapsedTime(s.Value.At, now) >= options.Value.IpWindow).Select(s => s.Key).ToList())
        {
            seen.Remove(key);
        }
    }

    /// <summary>The same id and name as the internal security events, so one filter finds them all.</summary>
    [LoggerMessage(EventId = 4000, EventName = "SecurityEvent", Level = LogLevel.Warning,
        Message = "Security event {Kind}: client {Client}, {Count} since the last one, at {At}")]
    private static partial void Log(ILogger logger, PublicAnomaly kind, string client, int count, DateTimeOffset at);

    private readonly record struct Seen(long At, int HeldBack);
}
