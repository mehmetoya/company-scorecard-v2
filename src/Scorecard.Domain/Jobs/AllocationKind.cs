namespace Scorecard.Domain.Jobs;

/// <summary>How a contract amount is spread over months (spec 0005, R-4).</summary>
public enum AllocationKind
{
    /// <summary>Tek seferlik: the whole amount in one month.</summary>
    OneTime = 1,

    /// <summary>Eşit taksit: 2–60 consecutive months.</summary>
    Installments = 2,

    /// <summary>Aylık bitişli: the amount split over the months from the first to the last.</summary>
    Monthly = 3,

    /// <summary>Aylık süresiz: the amount is each month's amount; no last month until the job is ended.</summary>
    OpenEnded = 4,
}
