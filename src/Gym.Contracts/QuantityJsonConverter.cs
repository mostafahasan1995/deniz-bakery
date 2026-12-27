using System.Text.Json;
using System.Text.Json.Serialization;

namespace Gym.Contracts;

/// <summary>
/// Writes a stock quantity without trailing zeros: a whole one as <c>12</c>, not <c>12.000</c>, so an app from before the
/// decimal quantities (v0.8) still reads it as a whole number.
/// </summary>
public sealed class QuantityJsonConverter : JsonConverter<decimal>
{
    public override decimal Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => reader.GetDecimal();

    public override void Write(Utf8JsonWriter writer, decimal value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteNumberValue(QuantityRules.Trim(value));
    }
}
