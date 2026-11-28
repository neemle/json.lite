using System;
using System.Buffers.Text;
using System.ComponentModel;
using System.Text.Json;

namespace Neemle.JsonLite;

[EditorBrowsable(EditorBrowsableState.Never)]
public static class JsonLiteRead
{
    internal static readonly JsonReaderOptions DefaultReaderOptions = default;

    public static JsonLiteException Fail(ref Utf8JsonReader reader, string message) =>
        new($"{message} Byte offset: {reader.TokenStartIndex}.");

    public static JsonLiteException Unexpected(ref Utf8JsonReader reader, string expected) =>
        Fail(ref reader, $"Expected {expected} but found {Describe(reader.TokenType)}.");

    public static JsonLiteException MissingRequired(string type, string members) =>
        new($"JSON for {type} is missing required members: {members}.");

    public static JsonLiteException Unmapped(ref Utf8JsonReader reader, string type) =>
        Fail(ref reader, $"JSON for {type} has a member it does not map: '{reader.GetString()}'.");

    public static void StartObject(ref Utf8JsonReader reader)
    {
        if (reader.TokenType != JsonTokenType.StartObject) throw Unexpected(ref reader, "an object");
    }

    public static void StartArray(ref Utf8JsonReader reader)
    {
        if (reader.TokenType != JsonTokenType.StartArray) throw Unexpected(ref reader, "an array");
    }

    public static bool NextProperty(ref Utf8JsonReader reader)
    {
        Advance(ref reader);
        return reader.TokenType == JsonTokenType.PropertyName;
    }

    public static bool NextItem(ref Utf8JsonReader reader)
    {
        Advance(ref reader);
        return reader.TokenType != JsonTokenType.EndArray;
    }

    public static int Match(ref Utf8JsonReader reader, JsonLiteReadOptions options, JsonLiteNames names) =>
        names.Match(ref reader, options);

    public static string Key(ref Utf8JsonReader reader) => reader.GetString()!;

    public static void Value(ref Utf8JsonReader reader) => Advance(ref reader);

    public static void Skip(ref Utf8JsonReader reader)
    {
        Advance(ref reader);
        if (!reader.TrySkip()) throw Fail(ref reader, "The reader does not hold the whole value.");
    }

    public static bool IsNull(ref Utf8JsonReader reader) => reader.TokenType == JsonTokenType.Null;

    public static string? String(ref Utf8JsonReader reader, JsonLiteReadOptions options) => reader.TokenType switch
    {
        JsonTokenType.String => reader.GetString(),
        JsonTokenType.Null => null,
        _ => throw Unexpected(ref reader, "a string"),
    };

    public static char Char(ref Utf8JsonReader reader, JsonLiteReadOptions options)
    {
        if (reader.TokenType != JsonTokenType.String) throw Unexpected(ref reader, "a string of one character");
        var text = reader.GetString()!;
        if (text.Length != 1) throw Fail(ref reader, "Expected a string of one character.");
        return text[0];
    }

    public static bool Boolean(ref Utf8JsonReader reader, JsonLiteReadOptions options) => reader.TokenType switch
    {
        JsonTokenType.True => true,
        JsonTokenType.False => false,
        _ => throw Unexpected(ref reader, "true or false"),
    };

    public static Guid Guid(ref Utf8JsonReader reader, JsonLiteReadOptions options)
    {
        if (reader.TokenType != JsonTokenType.String) throw Unexpected(ref reader, "a GUID string");
        return reader.TryGetGuid(out var value) ? value : throw Fail(ref reader, "The string is not a GUID.");
    }

    public static DateTime DateTime(ref Utf8JsonReader reader, JsonLiteReadOptions options)
    {
        if (reader.TokenType != JsonTokenType.String) throw Unexpected(ref reader, "an ISO 8601 date and time string");
        return reader.TryGetDateTime(out var value) ? value : throw Fail(ref reader, "The string is not an ISO 8601 date and time.");
    }

    public static DateTimeOffset DateTimeOffset(ref Utf8JsonReader reader, JsonLiteReadOptions options)
    {
        if (reader.TokenType != JsonTokenType.String) throw Unexpected(ref reader, "an ISO 8601 date and time string");
        return reader.TryGetDateTimeOffset(out var value) ? value : throw Fail(ref reader, "The string is not an ISO 8601 date and time with an offset.");
    }

    public static JsonElement Element(ref Utf8JsonReader reader, JsonLiteReadOptions options) => JsonElement.ParseValue(ref reader);

    public static byte Byte(ref Utf8JsonReader reader, JsonLiteReadOptions options) =>
        reader.TokenType == JsonTokenType.Number ? (reader.TryGetByte(out var v) ? v : throw Range(ref reader, "Byte"))
        : FromString(ref reader, options, "Byte", static (ReadOnlySpan<byte> s, out byte v, out int n) => Utf8Parser.TryParse(s, out v, out n));

    public static sbyte SByte(ref Utf8JsonReader reader, JsonLiteReadOptions options) =>
        reader.TokenType == JsonTokenType.Number ? (reader.TryGetSByte(out var v) ? v : throw Range(ref reader, "SByte"))
        : FromString(ref reader, options, "SByte", static (ReadOnlySpan<byte> s, out sbyte v, out int n) => Utf8Parser.TryParse(s, out v, out n));

    public static short Int16(ref Utf8JsonReader reader, JsonLiteReadOptions options) =>
        reader.TokenType == JsonTokenType.Number ? (reader.TryGetInt16(out var v) ? v : throw Range(ref reader, "Int16"))
        : FromString(ref reader, options, "Int16", static (ReadOnlySpan<byte> s, out short v, out int n) => Utf8Parser.TryParse(s, out v, out n));

    public static ushort UInt16(ref Utf8JsonReader reader, JsonLiteReadOptions options) =>
        reader.TokenType == JsonTokenType.Number ? (reader.TryGetUInt16(out var v) ? v : throw Range(ref reader, "UInt16"))
        : FromString(ref reader, options, "UInt16", static (ReadOnlySpan<byte> s, out ushort v, out int n) => Utf8Parser.TryParse(s, out v, out n));

    public static int Int32(ref Utf8JsonReader reader, JsonLiteReadOptions options) =>
        reader.TokenType == JsonTokenType.Number ? (reader.TryGetInt32(out var v) ? v : throw Range(ref reader, "Int32"))
        : FromString(ref reader, options, "Int32", static (ReadOnlySpan<byte> s, out int v, out int n) => Utf8Parser.TryParse(s, out v, out n));

    public static uint UInt32(ref Utf8JsonReader reader, JsonLiteReadOptions options) =>
        reader.TokenType == JsonTokenType.Number ? (reader.TryGetUInt32(out var v) ? v : throw Range(ref reader, "UInt32"))
        : FromString(ref reader, options, "UInt32", static (ReadOnlySpan<byte> s, out uint v, out int n) => Utf8Parser.TryParse(s, out v, out n));

    public static long Int64(ref Utf8JsonReader reader, JsonLiteReadOptions options) =>
        reader.TokenType == JsonTokenType.Number ? (reader.TryGetInt64(out var v) ? v : throw Range(ref reader, "Int64"))
        : FromString(ref reader, options, "Int64", static (ReadOnlySpan<byte> s, out long v, out int n) => Utf8Parser.TryParse(s, out v, out n));

    public static ulong UInt64(ref Utf8JsonReader reader, JsonLiteReadOptions options) =>
        reader.TokenType == JsonTokenType.Number ? (reader.TryGetUInt64(out var v) ? v : throw Range(ref reader, "UInt64"))
        : FromString(ref reader, options, "UInt64", static (ReadOnlySpan<byte> s, out ulong v, out int n) => Utf8Parser.TryParse(s, out v, out n));

    public static float Single(ref Utf8JsonReader reader, JsonLiteReadOptions options) =>
        reader.TokenType == JsonTokenType.Number ? (reader.TryGetSingle(out var v) ? v : throw Range(ref reader, "Single"))
        : FromString(ref reader, options, "Single", static (ReadOnlySpan<byte> s, out float v, out int n) => Utf8Parser.TryParse(s, out v, out n));

    public static double Double(ref Utf8JsonReader reader, JsonLiteReadOptions options) =>
        reader.TokenType == JsonTokenType.Number ? (reader.TryGetDouble(out var v) ? v : throw Range(ref reader, "Double"))
        : FromString(ref reader, options, "Double", static (ReadOnlySpan<byte> s, out double v, out int n) => Utf8Parser.TryParse(s, out v, out n));

    public static decimal Decimal(ref Utf8JsonReader reader, JsonLiteReadOptions options) =>
        reader.TokenType == JsonTokenType.Number ? (reader.TryGetDecimal(out var v) ? v : throw Range(ref reader, "Decimal"))
        : FromString(ref reader, options, "Decimal", static (ReadOnlySpan<byte> s, out decimal v, out int n) => Utf8Parser.TryParse(s, out v, out n));

    public static int MatchEnum(ref Utf8JsonReader reader, JsonLiteNames names) =>
        names.Match(ref reader, IgnoreCase);

    public static JsonLiteException UnknownEnum(ref Utf8JsonReader reader, string type) =>
        Fail(ref reader, $"The value is not a member of {type}.");

    public static bool EnumText<TNumber>(ref Utf8JsonReader reader, out TNumber value) where TNumber : struct, System.Numerics.IBinaryInteger<TNumber>
    {
        var text = reader.GetString()!.Trim();
        return TNumber.TryParse(text, System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out value);
    }

    public static void Number(ref Utf8JsonReader reader, string type)
    {
        if (reader.TokenType != JsonTokenType.Number) throw Unexpected(ref reader, "a number or a name for " + type);
    }

    private static readonly JsonLiteReadOptions IgnoreCase = new() { PropertyNameCaseInsensitive = true };

    private delegate bool Parser<T>(ReadOnlySpan<byte> source, out T value, out int consumed);

    private static T FromString<T>(ref Utf8JsonReader reader, JsonLiteReadOptions options, string type, Parser<T> parse)
    {
        if (reader.TokenType != JsonTokenType.String || !options.NumbersFromStrings)
            throw Unexpected(ref reader, "a number for " + type);
        ReadOnlySpan<byte> span = reader.HasValueSequence || reader.ValueIsEscaped
            ? System.Text.Encoding.UTF8.GetBytes(reader.GetString()!)
            : reader.ValueSpan;
        return parse(span, out var value, out var consumed) && consumed == span.Length
            ? value
            : throw Fail(ref reader, $"The string is not a {type} number.");
    }

    private static JsonLiteException Range(ref Utf8JsonReader reader, string type) =>
        Fail(ref reader, $"The number does not fit {type}.");

    private static void Advance(ref Utf8JsonReader reader)
    {
        if (!reader.Read()) throw Fail(ref reader, "The input ended inside a value.");
    }

    private static string Describe(JsonTokenType token) => token switch
    {
        JsonTokenType.StartObject => "an object",
        JsonTokenType.StartArray => "an array",
        JsonTokenType.String => "a string",
        JsonTokenType.Number => "a number",
        JsonTokenType.True or JsonTokenType.False => "a boolean",
        JsonTokenType.Null => "null",
        _ => token.ToString(),
    };
}
