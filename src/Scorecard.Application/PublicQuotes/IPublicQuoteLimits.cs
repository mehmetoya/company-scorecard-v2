namespace Scorecard.Application.PublicQuotes;

/// <summary>
/// The limits per key (spec 0009, R-8), counted for links that exist: a made-up key is answered before
/// it gets a counter. Each call takes one permit; a non-null result is the seconds to wait.
/// </summary>
public interface IPublicQuoteLimits
{
    int? TakeRequest(Guid linkId);

    int? TakeApproval(Guid linkId);
}
