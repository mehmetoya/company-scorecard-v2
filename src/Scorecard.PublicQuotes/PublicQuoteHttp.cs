using System.Globalization;
using Microsoft.AspNetCore.Http;
using Scorecard.Application.Common;
using Scorecard.Application.PublicQuotes;
using Scorecard.Domain.Quotes;

namespace Scorecard.PublicQuotes;

/// <summary>
/// The public module's HTTP contract. The key is read from the Authorization header and nowhere else:
/// not from the route, the query or the body, so no URL, access log or trace can hold it (plan 0009, R-1).
/// </summary>
internal static class PublicQuoteHttp
{
    private const string Scheme = "QuoteKey ";

    public static QuoteLinkKey? Key(HttpContext http)
    {
        var header = http.Request.Headers.Authorization;
        return header.Count == 1 && header[0] is { } value && value.StartsWith(Scheme, StringComparison.OrdinalIgnoreCase)
            ? QuoteLinkKey.Parse(value[Scheme.Length..])
            : null;
    }

    /// <summary>The client's address, for the record of a view or an approval.</summary>
    public static string ClientIp(HttpContext http) => ClientAddress.Text(http.Connection.RemoteIpAddress);

    public static IResult ToHttp(Result<PublicQuoteView> result, HttpContext http)
    {
        if (result.IsSuccess)
        {
            return Results.Ok(result.Value);
        }

        var error = result.Error!;
        var extensions = new Dictionary<string, object?>(StringComparer.Ordinal) { ["code"] = error.Code };
        switch (error.Kind)
        {
            case ErrorKind.Validation:
                return Results.ValidationProblem(error.Fields ?? new Dictionary<string, string[]>(), detail: error.Message);
            case ErrorKind.NotFound:
                return Results.Problem(error.Message, statusCode: StatusCodes.Status404NotFound, extensions: extensions);
            case ErrorKind.Conflict:
                return Results.Problem(error.Message, statusCode: StatusCodes.Status409Conflict, extensions: extensions);
            case ErrorKind.RateLimited:
                http.Response.Headers.RetryAfter = error.RetryAfterSeconds?.ToString(CultureInfo.InvariantCulture);
                extensions["retryAfter"] = error.RetryAfterSeconds;
                return Results.Problem(error.Message, statusCode: StatusCodes.Status429TooManyRequests, extensions: extensions);
            default:
                return Results.Problem(statusCode: StatusCodes.Status500InternalServerError);
        }
    }
}
