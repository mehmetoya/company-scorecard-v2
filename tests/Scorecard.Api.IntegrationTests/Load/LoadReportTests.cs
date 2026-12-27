using System.Text.Json.Nodes;

namespace Scorecard.Api.IntegrationTests.Load;

/// <summary>Spec 0017: the verdict over k6's numbers and the masking of the output. No container, so it runs in the fast profile.</summary>
public sealed class LoadReportTests
{
    [Fact]
    public void GoodNumbers_AreGreenEverywhere()
    {
        Assert.Empty(Judge(Good(), ci: true).Errors);
        Assert.Empty(Judge(Good(), ci: true).Warnings);
        Assert.Empty(Judge(Good(), ci: false).Warnings);
    }

    [Theory]
    [InlineData("scorecard", 2000.0)]
    [InlineData("scorecard", 5000.0)]
    [InlineData("quotes", 2000.0)]
    [InlineData("quotes", 5000.0)]
    public void SlowP95_IsRedInCi_AndAWarningLocally(string measured, double p95)
    {
        // As few samples as a slow machine still gives: one round per user. Slowness alone is never "missing".
        var numbers = Good();
        numbers["scorecard"] = Timing(300, 50);
        numbers["quotes"] = Timing(300, 25);
        numbers[measured]!["p95"] = p95;
        numbers["rounds"] = Rounds(1);

        var inCi = Judge(numbers, ci: true);
        Assert.Single(inCi.Errors);
        Assert.Empty(inCi.Warnings);

        var local = Judge(numbers, ci: false);
        Assert.Empty(local.Errors);
        Assert.Single(local.Warnings);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Report_ShowsTargetAndMeasuredValue(bool ci)
    {
        var numbers = Good();
        numbers["scorecard"] = Timing(412.4, 900);
        numbers["quotes"] = Timing(3210.6, 450);

        var report = Judge(numbers, ci);

        var text = report.ToString();
        Assert.Contains("OK    scorecard p95 412 ms (target < 2000 ms, 900 samples)", text, StringComparison.Ordinal);
        Assert.Contains(ci ? "RED   quote list p95 3211 ms (target < 2000 ms, 450 samples)" : "WARN  quote list p95 3211 ms (target < 2000 ms, 450 samples)", text, StringComparison.Ordinal);
        Assert.Contains("20 served, 40 refused with a wait (expected 20 and 40)", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("true", true)]
    [InlineData("1", true)]
    [InlineData("false", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Ci_IsReadFromItsVariable(string? value, bool ci) => Assert.Equal(ci, LoadReport.IsCi(value));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OneUnexpectedAnswer_IsRedEverywhere(bool ci)
    {
        var numbers = Good();
        numbers["unexpected"] = 1;

        Assert.Single(Judge(numbers, ci).Errors);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MissingMeasurement_ShortRun_OrIdleUser_IsRedEverywhere(bool ci)
    {
        foreach (var name in Good().Select(n => n.Key).ToList())
        {
            var without = Good();
            without.Remove(name);
            Assert.NotEmpty(Judge(without, ci).Errors);
        }

        AssertRed(n => n["scorecard"] = Timing(300, 49));
        AssertRed(n => n["quotes"] = Timing(300, 24));
        AssertRed(n => n["scorecard"]!["p95"] = null);
        AssertRed(n => n["loadMs"] = 59_999);
        AssertRed(n => n["rounds"]![17] = 0);
        AssertRed(n => n["rounds"]!.AsArray().RemoveAt(49));
        Assert.NotEmpty(LoadReport.Of(null, ci).Errors);
        Assert.NotEmpty(LoadReport.Of("not json", ci).Errors);
        Assert.NotEmpty(LoadReport.Of("{}", ci).Errors);

        void AssertRed(Action<JsonObject> change)
        {
            var numbers = Good();
            change(numbers);
            Assert.NotEmpty(Judge(numbers, ci).Errors);
        }
    }

    [Theory]
    [InlineData(true, 21, 39)]
    [InlineData(false, 21, 39)]
    [InlineData(true, 19, 41)]
    [InlineData(false, 19, 41)]
    [InlineData(true, 20, 39)]
    [InlineData(false, 0, 0)]
    public void PublicLimit_OtherThan20And40_IsRedEverywhere(bool ci, int served, int refused)
    {
        var numbers = Good();
        numbers["public"]!["served"] = served;
        numbers["public"]!["refused"] = refused;

        Assert.NotEmpty(Judge(numbers, ci).Errors);
    }

    [Theory]
    [InlineData("public", "refusedWithoutWait", 1)]
    [InlineData("public", "other", 1)]
    [InlineData("neighbour", "other", 1)]
    [InlineData("neighbour", "servedMeanwhile", 0)]
    public void PublicLimit_NoRetryAfter_ServerError_OrRefusedNeighbour_IsRedEverywhere(string who, string count, int value)
    {
        var numbers = Good();
        numbers[who]![count] = value;

        Assert.NotEmpty(Judge(numbers, ci: true).Errors);
        Assert.NotEmpty(Judge(numbers, ci: false).Errors);
    }

    [Fact]
    public void Secrets_AreMasked()
    {
        // Built here, so that the repo holds nothing that looks like a key.
        var password = "parola-" + new string('p', 12);
        var linkKey = string.Concat(Enumerable.Repeat("aB3_-", 9))[..43];
        var token = "eyJ" + new string('h', 12) + ".eyJ" + new string('b', 20) + "." + new string('s', 30);

        var text = LoadReport.Clean(
            $"Host=db;Password={password};Database=x | QuoteKey {linkKey} | Bearer {token} | at Scorecard.Api.IntegrationTests.Load.LoadStack.StartAsync()", [password, string.Empty]);

        Assert.DoesNotContain(password, text, StringComparison.Ordinal);
        Assert.DoesNotContain(linkKey, text, StringComparison.Ordinal);
        Assert.DoesNotContain("eyJ", text, StringComparison.Ordinal);
        Assert.DoesNotContain(new string('s', 30), text, StringComparison.Ordinal);

        // What a red run is read for stays readable.
        Assert.StartsWith("Host=db;Password=***;Database=x | QuoteKey ***", text, StringComparison.Ordinal);
        Assert.EndsWith("at Scorecard.Api.IntegrationTests.Load.LoadStack.StartAsync()", text, StringComparison.Ordinal);
    }

    private static LoadReport Judge(JsonObject numbers, bool ci) => LoadReport.Of(numbers.ToJsonString(), ci);

    private static JsonObject Good() => new()
    {
        ["scorecard"] = Timing(300, 900),
        ["quotes"] = Timing(400, 450),
        ["unexpected"] = 0,
        ["loadMs"] = 62_000,
        ["rounds"] = Rounds(18),
        ["public"] = new JsonObject { ["served"] = 20, ["refused"] = 40, ["refusedWithoutWait"] = 0, ["other"] = 0 },
        ["neighbour"] = new JsonObject { ["servedMeanwhile"] = 8, ["other"] = 0 },
    };

    private static JsonObject Timing(double p95, int count) => new() { ["p95"] = p95, ["count"] = count };

    private static JsonArray Rounds(int each) => [.. Enumerable.Repeat(each, 50).Select(r => (JsonNode)r)];
}
