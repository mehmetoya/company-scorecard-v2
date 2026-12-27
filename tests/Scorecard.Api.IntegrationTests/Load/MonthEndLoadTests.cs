using System.Globalization;
using System.Text.RegularExpressions;

namespace Scorecard.Api.IntegrationTests.Load;

/// <summary>
/// Spec 0017: the month end with 50 users at once, and one address that floods the public quote page.
/// A trait of its own keeps it out of the fast profile and out of the integration step (plan R-5).
/// </summary>
[Trait("Category", "Load")]
public sealed partial class MonthEndLoadTests(ITestOutputHelper output)
{
    private static readonly TimeSpan WholeTest = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan K6 = TimeSpan.FromMinutes(3);

    [Fact]
    public async Task MonthEnd_MeetsTheTargets()
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(WholeTest);
        IReadOnlyList<string> secrets = [];
        var errors = new List<string>();
        try
        {
            var stack = new LoadStack();
            await using (stack)
            {
                secrets = stack.Secrets;
                try
                {
                    errors.AddRange(await RunAsync(stack, secrets, timeout.Token));
                }
                catch (Exception e)
                {
                    errors.Add((timeout.IsCancellationRequested ? "stopped, or longer than the whole test may take: " : string.Empty) + e);
                }

                // Read before the container goes; a healthy API has nothing here.
                var apiErrors = await stack.ApiErrorsAsync(TestContext.Current.CancellationToken);
                if (apiErrors.Length > 0)
                {
                    output.WriteLine("{0}", LoadReport.Clean("API log, from its first error:" + Environment.NewLine + apiErrors, secrets));
                }
            }
        }
        catch (Exception e)
        {
            errors.Add(e.ToString());
        }

        // Any failure, a container that does not start included, may quote a connection string: only the
        // cleaned text leaves the test, never an exception itself (plan R-7).
        Assert.True(errors.Count == 0, LoadReport.Clean(string.Join(Environment.NewLine, errors), secrets));
    }

    private async Task<IReadOnlyList<string>> RunAsync(LoadStack stack, IReadOnlyList<string> secrets, CancellationToken cancellationToken)
    {
        void Print(string text) => output.WriteLine("{0}", LoadReport.Clean(text, secrets));

        // R-8: the limits are the product's own.
        string[] limits = ["Auth", "Api", "PublicQuotes"];
        Assert.DoesNotContain(stack.ApiEnvironment.Keys, k => limits.Contains(k.Split("__")[0], StringComparer.OrdinalIgnoreCase));

        await stack.StartDatabaseAsync(cancellationToken);
        var data = new LoadData(stack.ConnectionString, TimeProvider.System.GetUtcNow());
        await data.WriteAsync(stack.ConnectionString, stack.UserPassword, cancellationToken);

        // AC-2: no load before the volume is what the spec says.
        Assert.Equal(LoadReport.Users, data.Users.Count);
        Assert.Equal(Enumerable.Repeat(LoadData.Expected, LoadData.Organizations), await data.CountAsync(cancellationToken));
        Print(string.Create(CultureInfo.InvariantCulture, $"data: {LoadData.Organizations} organizations, each {LoadData.Expected}"));

        await stack.StartApiAsync(cancellationToken);
        using var k6Timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        k6Timeout.CancelAfter(K6);
        var run = await stack.RunK6Async(data, k6Timeout.Token);

        var ci = LoadReport.IsCi(Environment.GetEnvironmentVariable("CI"));
        var report = LoadReport.Of(run.Numbers, ci);
        Print(report.ToString());
        List<string> errors = [.. report.Errors];
        if (run.ExitCode != 0)
        {
            errors.Add($"k6 ended with exit code {run.ExitCode}");
        }

        if (errors.Count > 0)
        {
            var told = run.Log.Split('\n', StringSplitOptions.RemoveEmptyEntries).GroupBy(l => K6Time().Replace(l, string.Empty)).OrderByDescending(g => g.Count()).Take(20);
            Print("k6 log:" + Environment.NewLine + string.Join('\n', told.Select(g => $"{g.Count()} x {g.Key}")));
        }

        return errors;
    }

    [GeneratedRegex("^time=\"[^\"]*\" ")]
    private static partial Regex K6Time();
}
