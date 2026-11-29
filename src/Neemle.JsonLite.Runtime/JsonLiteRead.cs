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
        Fail(ref reader, $"JSON for {type} has a member it does not map: '{Text(ref reader)}'.");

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

    public static string Key(ref Utf8JsonReader reader) => Text(ref reader);

    public static void Value(ref Utf8JsonReader reader) => Advance(ref reader);

    public static void Skip(ref Utf8JsonReader reader)
    {
        Advance(ref reader);
        if (!reader.TrySkip()) throw Fail(ref reader, "The reader does not hold the whole value.");
    }

    public static bool IsNull(ref Utf8JsonReader reader) => reader.TokenType == JsonTokenType.Null;

    public static string? String(ref Utf8JsonReader reader, JsonLiteReadOptions options) => reader.TokenType switch
    {
        JsonTokenType.String => Text(ref reader),
        JsonTokenType.Null => null,
        _ => throw Unexpected(ref reader, "a string"),
    };

    public static char Char(ref Utf8JsonReader reader, JsonLiteReadOptions options)
    {
        if (reader.TokenType != JsonTokenType.String) throw Unexpected(ref reader, "a string of one character");
        var text = Text(ref reader);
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
        return Guarded(ref reader, static (ref Utf8JsonReader r, out Guid v) => r.TryGetGuid(out v), out var value) ? value : throw Fail(ref reader, "The string is not a GUID.");
    }

    public static DateTime DateTime(ref Utf8JsonReader reader, JsonLiteReadOptions options)
    {
        if (reader.TokenType != JsonTokenType.String) throw Unexpected(ref reader, "an ISO 8601 date and time string");
        return Guarded(ref reader, static (ref Utf8JsonReader r, out DateTime v) => r.TryGetDateTime(out v), out var value) ? value : throw Fail(ref reader, "The string is not an ISO 8601 date and time.");
    }

    public static DateTimeOffset DateTimeOffset(ref Utf8JsonReader reader, JsonLiteReadOptions options)
    {
        if (reader.TokenType != JsonTokenType.String) throw Unexpected(ref reader, "an ISO 8601 date and time string");
        return Guarded(ref reader, static (ref Utf8JsonReader r, out DateTimeOffset v) => r.TryGetDateTimeOffset(out v), out var value) ? value : throw Fail(ref reader, "The string is not an ISO 8601 date and time with an offset.");
    }

    public static DateOnly DateOnly(ref Utf8JsonReader reader, JsonLiteReadOptions options)
    {
        if (reader.TokenType != JsonTokenType.String) throw Unexpected(ref reader, "an ISO 8601 date string");
        if (!InLength(ref reader, DateLength, DateLength * MaxEscapeExpansion)) throw Fail(ref reader, NotADate);
        Span<byte> buffer = stackalloc byte[DateLength * MaxEscapeExpansion];
        ReadOnlySpan<byte> text = reader.HasValueSequence || reader.ValueIsEscaped ? buffer.Slice(0, Copy(ref reader, buffer)) : reader.ValueSpan;
        return TryDate(text, out var value) ? value : throw Fail(ref reader, NotADate);
    }

    public static TimeOnly TimeOnly(ref Utf8JsonReader reader, JsonLiteReadOptions options)
    {
        if (reader.TokenType != JsonTokenType.String) throw Unexpected(ref reader, "an ISO 8601 time string");
        if (!InLength(ref reader, MinTimeLength, MaxTimeLength * MaxEscapeExpansion)) throw Fail(ref reader, NotATime);
        Span<byte> buffer = stackalloc byte[MaxTimeLength * MaxEscapeExpansion];
        ReadOnlySpan<byte> text = reader.HasValueSequence || reader.ValueIsEscaped ? buffer.Slice(0, Copy(ref reader, buffer)) : reader.ValueSpan;
        return TryTime(text, out var value) ? value : throw Fail(ref reader, NotATime);
    }

    public static TimeSpan TimeSpan(ref Utf8JsonReader reader, JsonLiteReadOptions options)
    {
        if (reader.TokenType != JsonTokenType.String) throw Unexpected(ref reader, "a duration string");
        if (!InLength(ref reader, MinSpanLength, MaxSpanLength * MaxEscapeExpansion)) throw Fail(ref reader, NotADuration);
        Span<byte> buffer = stackalloc byte[MaxSpanLength * MaxEscapeExpansion];
        ReadOnlySpan<byte> text = reader.HasValueSequence || reader.ValueIsEscaped ? buffer.Slice(0, Copy(ref reader, buffer)) : reader.ValueSpan;
        return TrySpan(text, out var value) ? value : throw Fail(ref reader, NotADuration);
    }

    public static JsonElement Element(ref Utf8JsonReader reader, JsonLiteReadOptions options) => JsonElement.ParseValue(ref reader);

    public static JsonLiteValue Dynamic(ref Utf8JsonReader reader, JsonLiteReadOptions options) => JsonLiteValue.ReadValue(ref reader);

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

    // A JSON number token always parses as a float or a double; one beyond the range is an infinity, as System.Text.Json
    // reads it.
    public static float Single(ref Utf8JsonReader reader, JsonLiteReadOptions options) =>
        reader.TokenType == JsonTokenType.Number ? reader.GetSingle()
        : FromString(ref reader, options, "Single", static (ReadOnlySpan<byte> s, out float v, out int n) => Utf8Parser.TryParse(s, out v, out n));

    public static double Double(ref Utf8JsonReader reader, JsonLiteReadOptions options) =>
        reader.TokenType == JsonTokenType.Number ? reader.GetDouble()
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
        var text = Text(ref reader).Trim();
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
            ? System.Text.Encoding.UTF8.GetBytes(Text(ref reader))
            : reader.ValueSpan;
        return parse(span, out var value, out var consumed) && consumed == span.Length
            ? value
            : throw Fail(ref reader, $"The string is not a {type} number.");
    }

    internal static string Text(ref Utf8JsonReader reader)
    {
        try
        {
            return reader.GetString()!;
        }
        catch (InvalidOperationException)
        {
            throw Fail(ref reader, NotText);
        }
    }

    private static int Copy(ref Utf8JsonReader reader, scoped Span<byte> buffer)
    {
        try
        {
            return reader.CopyString(buffer);
        }
        catch (InvalidOperationException)
        {
            throw Fail(ref reader, NotText);
        }
    }

    private delegate bool TryRead<T>(ref Utf8JsonReader reader, out T value);

    private static bool Guarded<T>(ref Utf8JsonReader reader, TryRead<T> read, out T value)
    {
        try
        {
            return read(ref reader, out value);
        }
        catch (InvalidOperationException)
        {
            throw Fail(ref reader, NotText);
        }
    }

    private const string NotText = "The string is not valid UTF-8 text: it holds an invalid byte sequence or a lone surrogate escape.";
    private const string NotADate = "The string is not an ISO 8601 date (yyyy-MM-dd).";
    private const string NotATime = "The string is not a time of day (HH:mm[:ss[.fffffff]]).";
    private const string NotADuration = "The string is not a duration ([-][d.]hh:mm:ss[.fffffff]).";
    private const int MaxEscapeExpansion = 6;
    private const int DateLength = 10;
    private const int MinTimeLength = 3;
    private const int MaxTimeLength = 16;
    private const int MinSpanLength = 1;
    private const int MaxSpanLength = 26;

    private static bool InLength(ref Utf8JsonReader reader, int min, int max)
    {
        var length = reader.HasValueSequence ? reader.ValueSequence.Length : reader.ValueSpan.Length;
        return length >= min && length <= max;
    }

    private static bool TryDate(ReadOnlySpan<byte> text, out DateOnly value)
    {
        value = default;
        if (text.Length != DateLength || text[4] != (byte)'-' || text[7] != (byte)'-') return false;
        if (!TryDigits(text.Slice(0, 4), out var year) || !TryDigits(text.Slice(5, 2), out var month)
            || !TryDigits(text.Slice(8, 2), out var day)) return false;
        if (year < 1 || month < 1 || month > 12 || day < 1 || day > System.DateTime.DaysInMonth(year, month)) return false;
        value = new DateOnly(year, month, day);
        return true;
    }

    private static bool TryDigits(ReadOnlySpan<byte> text, out int value)
    {
        value = 0;
        foreach (var b in text)
        {
            if (b < (byte)'0' || b > (byte)'9') return false;
            value = value * 10 + (b - '0');
        }
        return true;
    }

    private static bool TryTime(ReadOnlySpan<byte> text, out TimeOnly value)
    {
        value = default;
        var separator = text.IndexOfAny((byte)'.', (byte)':');
        if (text.Length == 0 || text[0] < (byte)'0' || text[0] > (byte)'9' || separator < 0 || text[separator] == (byte)'.') return false;
        if (!Utf8Parser.TryParse(text, out TimeSpan span, out var consumed, 'c') || consumed != text.Length) return false;
        // Without a sign or a day part the 'c' format takes hours up to 23 and seven fraction digits: a time of day.
        value = System.TimeOnly.FromTimeSpan(span);
        return true;
    }

    private static bool TrySpan(ReadOnlySpan<byte> text, out TimeSpan value)
    {
        value = default;
        if (text.Length == 0 || (text[0] != (byte)'-' && (text[0] < (byte)'0' || text[0] > (byte)'9'))) return false;
        return Utf8Parser.TryParse(text, out value, out var consumed, 'c') && consumed == text.Length;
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
