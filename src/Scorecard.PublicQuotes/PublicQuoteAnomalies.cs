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
/// Anyone can cause them, so they are not written per request: for each kind and address the first in a
/// window is, and when the window ends the number held back after it. The key is never part of it.
/// </summary>
internal sealed partial class PublicQuoteAnomalies : IDisposable
{
    /// <summary>Kinds and addresses per window: bounds the memory and the log when the requests come from ever new addresses.</summary>
    private const int MaxTracked = 1_000;
    private const string Other = "other";

    private readonly ILogger<PublicQuoteAnomalies> logger;
    private readonly TimeProvider clock;
    private readonly ITimer window;
    private readonly Lock gate = new();
    private readonly Dictionary<(PublicAnomaly Kind, string Client), int> heldBack = [];

    public PublicQuoteAnomalies(ILogger<PublicQuoteAnomalies> logger, IOptions<PublicQuoteOptions> options, TimeProvider clock)
    {
        this.logger = logger;
        this.clock = clock;
        var length = options.Value.IpWindow;
        // The first public request creates this; without the suppression every later event would carry its trace and scopes.
        using (ExecutionContext.SuppressFlow())
        {
            window = clock.CreateTimer(_ => CloseWindow(), null, length, length);
        }
    }

    public void Dispose() => window.Dispose();

    /// <summary>Reads the answer the endpoint or the rate limiter gave; the client gets it unchanged.</summary>
    public void Observe(HttpContext http)
    {
        PublicAnomaly? kind = http.Response.StatusCode switch
        {
            StatusCodes.Status404NotFound => PublicAnomaly.InvalidLink,
            StatusCodes.Status429TooManyRequests => PublicAnomaly.LimitReached,
            _ => null,
        };
        if (kind is { } found && IsFirst(found, ClientAddress.Partition(http.Connection.RemoteIpAddress), out var client))
        {
            Log(logger, found, client, 1, clock.GetUtcNow());
        }
    }

    private bool IsFirst(PublicAnomaly kind, string address, out string client)
    {
        lock (gate)
        {
            client = heldBack.Count < MaxTracked || heldBack.ContainsKey((kind, address)) ? address : Other;
            var key = (kind, client);
            if (heldBack.TryGetValue(key, out var count))
            {
                heldBack[key] = count + 1;
                return false;
            }

            heldBack[key] = 0;
            return true;
        }
    }

    private void CloseWindow()
    {
        List<KeyValuePair<(PublicAnomaly Kind, string Client), int>> rest;
        lock (gate)
        {
            rest = [.. heldBack.Where(h => h.Value > 0)];
            heldBack.Clear();
        }

        foreach (var ((kind, client), count) in rest)
        {
            Log(logger, kind, client, count, clock.GetUtcNow());
        }
    }

    /// <summary>The same id and name as the internal security events, so one filter finds them all.</summary>
    [LoggerMessage(EventId = 4000, EventName = "SecurityEvent", Level = LogLevel.Warning,
        Message = "Security event {Kind}: client {Client}, {Count} times, at {At}")]
    private static partial void Log(ILogger logger, PublicAnomaly kind, string client, int count, DateTimeOffset at);
}
