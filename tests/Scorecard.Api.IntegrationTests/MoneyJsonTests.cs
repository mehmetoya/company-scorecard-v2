using System.Text.Json;
using Scorecard.Api.Http;
using Scorecard.Domain.Common;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Fast (no Integration trait): runs in test-unit. Known trap 4.</summary>
public sealed class MoneyJsonTests
{
    private static readonly JsonSerializerOptions Options = new() { Converters = { new MoneyJsonConverter() } };

    [Fact]
    public void Serialize_Money_IsInvariantString()
    {
        Assert.Equal("\"1234567.89\"", JsonSerializer.Serialize(new Money(1234567.89m), Options));
    }

    [Fact]
    public void Deserialize_String_RoundTripsExactly()
    {
        Assert.Equal(new Money(0.1m) + new Money(0.2m), JsonSerializer.Deserialize<Money>("\"0.30\"", Options));
    }
}
