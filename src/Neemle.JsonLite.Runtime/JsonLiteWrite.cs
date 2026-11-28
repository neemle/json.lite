using System.ComponentModel;
using System.Text.Json;

namespace Neemle.JsonLite;

[EditorBrowsable(EditorBrowsableState.Never)]
public static class JsonLiteWrite
{
    internal static readonly JsonWriterOptions DefaultWriterOptions = default;

    public static void String(Utf8JsonWriter writer, string? value)
    {
        if (value is null) writer.WriteNullValue();
        else writer.WriteStringValue(value);
    }

    public static void Char(Utf8JsonWriter writer, char value) =>
        writer.WriteStringValue(System.MemoryExtensions.AsSpan(new[] { value }));

    public static void Element(Utf8JsonWriter writer, JsonElement value) => value.WriteTo(writer);
}
