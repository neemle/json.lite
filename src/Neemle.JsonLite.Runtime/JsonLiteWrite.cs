using System;
using System.Buffers.Text;
using System.ComponentModel;
using System.Globalization;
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

    public static void Dynamic(Utf8JsonWriter writer, JsonLiteValue? value)
    {
        if (value is null) writer.WriteNullValue();
        else value.WriteTo(writer);
    }

    public static void DateOnly(Utf8JsonWriter writer, DateOnly value)
    {
        Span<byte> buffer = stackalloc byte[10];
        value.TryFormat(buffer, out var written, "O", CultureInfo.InvariantCulture);
        writer.WriteStringValue(buffer.Slice(0, written));
    }

    public static void TimeOnly(Utf8JsonWriter writer, TimeOnly value) => TimeSpan(writer, value.ToTimeSpan());

    public static void TimeSpan(Utf8JsonWriter writer, TimeSpan value)
    {
        Span<byte> buffer = stackalloc byte[26];
        Utf8Formatter.TryFormat(value, buffer, out var written, 'c');
        writer.WriteStringValue(buffer.Slice(0, written));
    }
}
