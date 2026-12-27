using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Scorecard.Api.IntegrationTests.Load;

/// <summary>What k6 counted (tests/load/month-end.js, handleSummary). A number it did not write is null, never zero.</summary>
internal sealed record LoadNumbers(
    LoadTiming? Scorecard, LoadTiming? Quotes, int? Unexpected, double? LoadMs, IReadOnlyList<int>? Rounds, PublicCounts? Public, NeighbourCounts? Neighbour);

internal sealed record LoadTiming(double? P95, int? Count);

/// <summary>The answers to one address that asks for a public quote too often.</summary>
internal sealed record PublicCounts(int? Served, int? Refused, int? RefusedWithoutWait, int? Other);

/// <summary>The answers to a customer at another address, all of them and those given since the burst began.</summary>
internal sealed record NeighbourCounts(int? ServedMeanwhile, int? Other);

/// <summary>
/// The verdict over one load run (spec 0017). A missed speed target depends on the machine: red in CI,
/// a warning elsewhere (R-5). Everything else is red everywhere: a wrong answer, a public limit that does
/// not hold, and a run that measured too little to say anything (R-6, plan R-3).
/// </summary>
internal sealed partial class LoadReport
{
    public const int Users = 50;

    /// <summary>Only Owner and Finance read the whole organization's quotes; a lighter list would hide a slow one (plan R-4).</summary>
    public const int QuoteReaders = 25;

    private const double TargetMs = 2000;
    private const double MinLoadMs = 60_000;
    private const int PublicServed = 20;
    private const int PublicRefused = 40;

    private readonly List<string> lines = [];
    private readonly List<string> errors = [];
    private readonly List<string> warnings = [];

    private LoadReport()
    {
    }

    public IReadOnlyList<string> Errors => errors;

    public IReadOnlyList<string> Warnings => warnings;

    /// <param name="json">The file k6 wrote; null when it wrote none.</param>
    /// <param name="ci">Whether a missed speed target is red.</param>
    public static LoadReport Of(string? json, bool ci)
    {
        var report = new LoadReport();
        if (Read(json) is not { } numbers)
        {
            report.Judge(false, "k6 wrote no readable numbers");
            return report;
        }

        report.Speed("scorecard", numbers.Scorecard, Users, ci);
        report.Speed("quote list", numbers.Quotes, QuoteReaders, ci);
        report.Judge(numbers.Unexpected == 0, $"unexpected answers: {Text(numbers.Unexpected)} (expected 0)");

        var working = numbers.Rounds?.Count(r => r > 0);
        report.Judge(
            working == Users && numbers.Rounds!.Count == Users && numbers.LoadMs >= MinLoadMs,
            $"{Text(working)} of {Users} users worked, {Text(numbers.Rounds?.Sum())} rounds in {Text(numbers.LoadMs / 1000)} s (expected all of them, for at least {Text(MinLoadMs / 1000)} s)");

        var publicPage = numbers.Public;
        report.Judge(
            publicPage is { Served: PublicServed, Refused: PublicRefused, RefusedWithoutWait: 0, Other: 0 },
            $"public page, one address: {Text(publicPage?.Served)} served, {Text(publicPage?.Refused)} refused with a wait (expected {PublicServed} and {PublicRefused}), {Text(publicPage?.RefusedWithoutWait)} refused without one, {Text(publicPage?.Other)} other answers");

        var neighbour = numbers.Neighbour;
        report.Judge(
            neighbour is { ServedMeanwhile: > 0, Other: 0 },
            $"public page, another address: {Text(neighbour?.ServedMeanwhile)} served meanwhile (expected at least 1), {Text(neighbour?.Other)} other answers");
        return report;
    }

    /// <summary>The CI variable that GitHub and the other hosts set.</summary>
    public static bool IsCi(string? variable) =>
        !string.IsNullOrWhiteSpace(variable) && variable != "0" && !string.Equals(variable, "false", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The one way out for everything a run prints (plan R-7): the run's own secrets, any JWT, and any text
    /// long enough to be a link's key or a refresh token.
    /// </summary>
    public static string Clean(string text, IEnumerable<string> secrets)
    {
        foreach (var secret in secrets.Where(s => s.Length > 0))
        {
            text = text.Replace(secret, Mask, StringComparison.Ordinal);
        }

        return LongKey().Replace(Jwt().Replace(text, Mask), Mask);
    }

    public override string ToString() => string.Join(Environment.NewLine, lines);

    private const string Mask = "***";

    [GeneratedRegex(@"eyJ[A-Za-z0-9_-]*(\.[A-Za-z0-9_-]+)*")]
    private static partial Regex Jwt();

    [GeneratedRegex("[A-Za-z0-9_-]{40,}")]
    private static partial Regex LongKey();

    private static LoadNumbers? Read(string? json)
    {
        try
        {
            return json is null ? null : JsonSerializer.Deserialize<LoadNumbers>(json, JsonSerializerOptions.Web);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string Text(double? value) => value?.ToString("0.#", CultureInfo.InvariantCulture) ?? "no";

    private void Speed(string what, LoadTiming? timing, int minSamples, bool ci)
    {
        if (timing is not { P95: { } p95, Count: { } count } || count < minSamples)
        {
            Judge(false, $"{what} p95 not measured ({Text(timing?.Count)} samples, expected at least {minSamples})");
            return;
        }

        Judge(p95 < TargetMs, string.Create(CultureInfo.InvariantCulture, $"{what} p95 {p95:0} ms (target < {TargetMs:0} ms, {count} samples)"), onlyWarn: !ci);
    }

    private void Judge(bool holds, string line, bool onlyWarn = false)
    {
        lines.Add((holds ? "OK    " : onlyWarn ? "WARN  " : "RED   ") + line);
        if (!holds)
        {
            (onlyWarn ? warnings : errors).Add(line);
        }
    }
}
