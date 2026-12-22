using System.Globalization;
using System.Text;
using System.Text.Json;

namespace BatamSg.Api.Services;

/// <summary>
/// Canonical JSON: object keys sorted ordinal, no insignificant whitespace, numbers normalized.
/// The frontend must implement the same rules before calling SHA-256.
/// </summary>
public sealed class CanonicalJsonService
{
    public string Canonicalize(string json)
    {
        if (!string.IsNullOrEmpty(json) && json[0] == '\uFEFF')
        {
            json = json[1..];
        }

        using var document = JsonDocument.Parse(json);
        return Canonicalize(document.RootElement);
    }

    public string Canonicalize(JsonElement element)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = false }))
        {
            WriteElement(element, writer);
            writer.Flush();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void WriteElement(JsonElement element, Utf8JsonWriter writer)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (var property in element.EnumerateObject().OrderBy(p => p.Name, StringComparer.Ordinal))
                {
                    if (!seen.Add(property.Name))
                    {
                        throw new InvalidOperationException($"Duplicate JSON property: {property.Name}");
                    }

                    writer.WritePropertyName(property.Name);
                    WriteElement(property.Value, writer);
                }

                writer.WriteEndObject();
                break;

            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in element.EnumerateArray())
                {
                    WriteElement(item, writer);
                }

                writer.WriteEndArray();
                break;

            case JsonValueKind.String:
                writer.WriteStringValue(element.GetString());
                break;

            case JsonValueKind.Number:
                if (element.TryGetInt64(out var integer))
                {
                    writer.WriteNumberValue(integer);
                }
                else if (element.TryGetDecimal(out var decimalValue))
                {
                    var normalized = decimalValue.ToString("0.############################", CultureInfo.InvariantCulture);
                    writer.WriteRawValue(normalized, skipInputValidation: true);
                }
                else
                {
                    throw new InvalidOperationException(
                        "Canonical JSON supports integer/decimal numbers only (no exponent/NaN).");
                }

                break;

            case JsonValueKind.True:
                writer.WriteBooleanValue(true);
                break;

            case JsonValueKind.False:
                writer.WriteBooleanValue(false);
                break;

            case JsonValueKind.Null:
                writer.WriteNullValue();
                break;

            default:
                throw new InvalidOperationException($"Unsupported JSON value kind: {element.ValueKind}");
        }
    }
}
