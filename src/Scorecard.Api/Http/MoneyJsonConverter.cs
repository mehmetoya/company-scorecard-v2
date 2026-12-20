using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Scorecard.Domain.Common;

namespace Scorecard.Api.Http;

/// <summary>Money travels as a string ("12500.00") so no JavaScript number ever holds it (Known trap 4).</summary>
public sealed class MoneyJsonConverter : JsonConverter<Money>
{
    public override Money Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        new(decimal.Parse(reader.GetString() ?? throw new JsonException("money must be a string"), NumberStyles.Number, CultureInfo.InvariantCulture));

    public override void Write(Utf8JsonWriter writer, Money value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStringValue(value.ToString());
    }
}
