using System.Net.Http.Json;

namespace Scorecard.Api.IntegrationTests.Infrastructure;

internal sealed record MonthTargetDto(string Period, string? Amount);

internal sealed record QuarterTargetDto(int Quarter, string? MonthsTotal, string? Manual, string? Difference);

internal sealed record TargetHistoryDto(DateTimeOffset At, string? By, string? Period, int? Quarter, string? Before, string? After);

internal sealed record TargetsDto(
    int Year, IReadOnlyList<int> Years, uint? Version, IReadOnlyList<MonthTargetDto> Months, IReadOnlyList<QuarterTargetDto> Quarters,
    string? Total, IReadOnlyList<TargetHistoryDto> History);

internal sealed record MonthPointDto(string Period, string? Target, string Actual);

internal sealed record ScorecardDto(
    string QuarterLabel, string? QuarterTarget, string QuarterActual, long? QuarterPercent, string MonthIncome, string MonthNet,
    string Overdue, int OverdueCount, IReadOnlyList<MonthPointDto> LastSixMonths, IReadOnlyList<OverdueItemDto> OverdueItems);

/// <summary>Target API calls for the spec 0007 suites.</summary>
internal static class TargetCalls
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Twelve amounts, blank except the given ones; months count from 1 in fiscal order.</summary>
    public static string?[] Months(params (int Month, string? Amount)[] set) => Cells(12, set);

    public static string?[] Quarters(params (int Quarter, string? Amount)[] set) => Cells(4, set);

    public static async Task<TargetsDto> TargetsAsync(this HttpClient client, int? year = null) =>
        (await client.GetFromJsonAsync<TargetsDto>("/api/targets" + (year is null ? "" : $"?year={year}"), QuoteCalls.Json, Ct))!;

    public static Task<HttpResponseMessage> SaveTargetsAsync(this HttpClient client, uint? version, string?[] months, string?[]? quarters = null, int year = 2026) =>
        client.PutAsJsonAsync("/api/targets", new { year, version, months, quarters = quarters ?? Quarters() }, Ct);

    public static async Task<TargetsDto> ReadTargetsAsync(this HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"{(int)response.StatusCode}: {await response.Content.ReadAsStringAsync(Ct)}");
        }

        return (await response.Content.ReadFromJsonAsync<TargetsDto>(QuoteCalls.Json, Ct))!;
    }

    public static async Task<ScorecardDto> ScorecardAsync(this HttpClient client) =>
        (await client.GetFromJsonAsync<ScorecardDto>("/api/scorecard", QuoteCalls.Json, Ct))!;

    private static string?[] Cells(int count, (int Index, string? Amount)[] set)
    {
        var cells = new string?[count];
        foreach (var (index, amount) in set)
        {
            cells[index - 1] = amount;
        }

        return cells;
    }
}
