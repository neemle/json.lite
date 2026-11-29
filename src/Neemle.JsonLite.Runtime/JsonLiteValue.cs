using System;
using System.Buffers;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;

namespace Neemle.JsonLite;

public enum JsonLiteKind
{
    Null,
    Bool,
    Number,
    String,
    Array,
    Object,
}

// An immutable JSON value of any shape. A number keeps the text it was read or built with, so a value is written back
// byte for byte as System.Text.Json writes the JsonElement read from the same input. An object keeps its members in
// order, repeated names included; a lookup by name finds the last member with that name, as JsonElement does.
// Equality is the JSON data model's, as JsonElement.DeepEquals decides it: numbers by value, strings ordinally, arrays
// in order, objects whatever the order of their members, members sharing a name in the order they appear.
public sealed class JsonLiteValue : IEquatable<JsonLiteValue>
{
    private static readonly JsonLiteValue[] NoItems = System.Array.Empty<JsonLiteValue>();
    private static readonly KeyValuePair<string, JsonLiteValue>[] NoMembers = System.Array.Empty<KeyValuePair<string, JsonLiteValue>>();

    private readonly JsonLiteKind kind;
    private readonly bool flag;
    private readonly string? text;
    private readonly byte[]? number;
    private readonly JsonLiteValue[] items = NoItems;
    private readonly KeyValuePair<string, JsonLiteValue>[] members = NoMembers;
    private NumberKey? numberKey;
    private int hash;

    private JsonLiteValue(JsonLiteKind kind) => this.kind = kind;

    private JsonLiteValue(bool value) : this(JsonLiteKind.Bool) => flag = value;

    private JsonLiteValue(string value) : this(JsonLiteKind.String) => text = value;

    private JsonLiteValue(byte[] utf8Number) : this(JsonLiteKind.Number) => number = utf8Number;

    private JsonLiteValue(JsonLiteValue[] items) : this(JsonLiteKind.Array) => this.items = items;

    private JsonLiteValue(KeyValuePair<string, JsonLiteValue>[] members) : this(JsonLiteKind.Object) => this.members = members;

    public static JsonLiteValue Null { get; } = new(JsonLiteKind.Null);

    public static JsonLiteValue True { get; } = new(true);

    public static JsonLiteValue False { get; } = new(false);

    public JsonLiteKind Kind => kind;

    public bool IsNull => kind == JsonLiteKind.Null;

    public static JsonLiteValue Bool(bool value) => value ? True : False;

    public static JsonLiteValue String(string? value)
    {
        if (value is null) return Null;
        RequireWellFormed(value, nameof(value));
        return new JsonLiteValue(value);
    }

    public static JsonLiteValue Number(int value) => FromWriter(w => w.WriteNumberValue(value));

    public static JsonLiteValue Number(long value) => FromWriter(w => w.WriteNumberValue(value));

    public static JsonLiteValue Number(ulong value) => FromWriter(w => w.WriteNumberValue(value));

    public static JsonLiteValue Number(decimal value) => FromWriter(w => w.WriteNumberValue(value));

    public static JsonLiteValue Number(double value)
    {
        if (!double.IsFinite(value)) throw new ArgumentOutOfRangeException(nameof(value), value, "JSON has no number for NaN or an infinity.");
        return FromWriter(w => w.WriteNumberValue(value));
    }

    // The number exactly as written, for instance "1.50" or "1e2". Anything that is not one JSON number token, with no
    // whitespace around it, is a FormatException.
    public static JsonLiteValue NumberFromText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var utf8 = Encoding.UTF8.GetBytes(text);
        var reader = new Utf8JsonReader(utf8);
        try
        {
            if (reader.Read() && reader.TokenType == JsonTokenType.Number && reader.TokenStartIndex == 0
                && reader.BytesConsumed == utf8.Length && !reader.Read())
                return new JsonLiteValue(utf8);
        }
        catch (JsonException)
        {
        }
        throw new FormatException($"'{text}' is not a JSON number.");
    }

    public static JsonLiteValue Array(params JsonLiteValue?[] items)
    {
        ArgumentNullException.ThrowIfNull(items);
        return Array((IEnumerable<JsonLiteValue?>)items);
    }

    public static JsonLiteValue Array(IEnumerable<JsonLiteValue?> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        var list = new List<JsonLiteValue>();
        foreach (var item in items) list.Add(item ?? Null);
        return new JsonLiteValue(list.ToArray());
    }

    public static JsonLiteValue Object(params (string Name, JsonLiteValue? Value)[] members)
    {
        ArgumentNullException.ThrowIfNull(members);
        var list = new List<KeyValuePair<string, JsonLiteValue?>>(members.Length);
        foreach (var (name, value) in members) list.Add(new KeyValuePair<string, JsonLiteValue?>(name, value));
        return Object(list);
    }

    public static JsonLiteValue Object(IEnumerable<KeyValuePair<string, JsonLiteValue?>> members)
    {
        ArgumentNullException.ThrowIfNull(members);
        var list = new List<KeyValuePair<string, JsonLiteValue>>();
        foreach (var (name, value) in members)
        {
            ArgumentNullException.ThrowIfNull(name, nameof(members));
            RequireWellFormed(name, nameof(members));
            list.Add(new KeyValuePair<string, JsonLiteValue>(name, value ?? Null));
        }
        return new JsonLiteValue(list.ToArray());
    }

    public static implicit operator JsonLiteValue(string? value) => String(value);

    public static implicit operator JsonLiteValue(bool value) => Bool(value);

    public static implicit operator JsonLiteValue(int value) => Number(value);

    public static implicit operator JsonLiteValue(long value) => Number(value);

    public static implicit operator JsonLiteValue(decimal value) => Number(value);

    public static implicit operator JsonLiteValue(double value) => Number(value);

    public bool TryGetBool(out bool value)
    {
        value = flag;
        return kind == JsonLiteKind.Bool;
    }

    public bool TryGetString(out string value)
    {
        value = kind == JsonLiteKind.String ? text! : "";
        return kind == JsonLiteKind.String;
    }

    public bool TryGetNumberText(out string value)
    {
        value = kind == JsonLiteKind.Number ? Encoding.UTF8.GetString(number!) : "";
        return kind == JsonLiteKind.Number;
    }

    public bool TryGetInt32(out int value)
    {
        value = 0;
        if (kind != JsonLiteKind.Number) return false;
        var reader = NumberReader();
        return reader.TryGetInt32(out value);
    }

    public bool TryGetInt64(out long value)
    {
        value = 0;
        if (kind != JsonLiteKind.Number) return false;
        var reader = NumberReader();
        return reader.TryGetInt64(out value);
    }

    public bool TryGetDouble(out double value)
    {
        value = 0;
        if (kind != JsonLiteKind.Number) return false;
        var reader = NumberReader();
        return reader.TryGetDouble(out value);
    }

    public bool TryGetDecimal(out decimal value)
    {
        value = 0;
        if (kind != JsonLiteKind.Number) return false;
        var reader = NumberReader();
        return reader.TryGetDecimal(out value);
    }

    public bool TryGetArray(out IReadOnlyList<JsonLiteValue> items)
    {
        items = kind == JsonLiteKind.Array ? new ReadOnlyCollection<JsonLiteValue>(this.items) : NoItems;
        return kind == JsonLiteKind.Array;
    }

    public bool TryGetObject(out IReadOnlyList<KeyValuePair<string, JsonLiteValue>> members)
    {
        members = kind == JsonLiteKind.Object ? new ReadOnlyCollection<KeyValuePair<string, JsonLiteValue>>(this.members) : NoMembers;
        return kind == JsonLiteKind.Object;
    }

    public bool TryGetProperty(string name, out JsonLiteValue value)
    {
        ArgumentNullException.ThrowIfNull(name);
        value = Null;
        if (kind != JsonLiteKind.Object) return false;
        for (var i = members.Length - 1; i >= 0; i--)
        {
            if (!string.Equals(members[i].Key, name, StringComparison.Ordinal)) continue;
            value = members[i].Value;
            return true;
        }
        return false;
    }

    public bool GetBool() => TryGetBool(out var value) ? value : throw WrongKind(JsonLiteKind.Bool);

    public string GetString() => TryGetString(out var value) ? value : throw WrongKind(JsonLiteKind.String);

    public string GetNumberText() => TryGetNumberText(out var value) ? value : throw WrongKind(JsonLiteKind.Number);

    public int GetInt32() => TryGetInt32(out var value) ? value : throw NotRepresentable("Int32");

    public long GetInt64() => TryGetInt64(out var value) ? value : throw NotRepresentable("Int64");

    public double GetDouble() => TryGetDouble(out var value) ? value : throw NotRepresentable("Double");

    public decimal GetDecimal() => TryGetDecimal(out var value) ? value : throw NotRepresentable("Decimal");

    public IReadOnlyList<JsonLiteValue> Items => TryGetArray(out var value) ? value : throw WrongKind(JsonLiteKind.Array);

    public IReadOnlyList<KeyValuePair<string, JsonLiteValue>> Properties =>
        TryGetObject(out var value) ? value : throw WrongKind(JsonLiteKind.Object);

    // The number of items of an array or members of an object.
    public int Count => kind switch
    {
        JsonLiteKind.Array => items.Length,
        JsonLiteKind.Object => members.Length,
        _ => throw new InvalidOperationException($"A JSON {Describe(kind)} has no count; only an array or an object has one."),
    };

    public JsonLiteValue this[int index] => kind == JsonLiteKind.Array
        ? (uint)index < (uint)items.Length ? items[index] : throw new ArgumentOutOfRangeException(nameof(index))
        : throw WrongKind(JsonLiteKind.Array);

    // The last member with that name, or null when the object has none.
    public JsonLiteValue? this[string name] => kind == JsonLiteKind.Object
        ? TryGetProperty(name, out var value) ? value : null
        : throw WrongKind(JsonLiteKind.Object);

    public static JsonLiteValue Parse(string json) => JsonCodec<JsonLiteValue>.Deserialize(json);

    public static JsonLiteValue Parse(ReadOnlySpan<byte> utf8Json) => JsonCodec<JsonLiteValue>.Deserialize(utf8Json);

    // Reads one value; the reader is positioned on its first token (or before any token) and is left on its last.
    public static JsonLiteValue Read(ref Utf8JsonReader reader)
    {
        if (reader.TokenType == JsonTokenType.None && !reader.Read())
            throw JsonLiteRead.Fail(ref reader, "The input does not contain any JSON tokens.");
        return ReadValue(ref reader);
    }

    public void WriteTo(Utf8JsonWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        RuntimeHelpers.EnsureSufficientExecutionStack();
        switch (kind)
        {
            case JsonLiteKind.Null: writer.WriteNullValue(); break;
            case JsonLiteKind.Bool: writer.WriteBooleanValue(flag); break;
            case JsonLiteKind.String: writer.WriteStringValue(text); break;
            case JsonLiteKind.Number: WriteNumber(writer, number!); break;
            case JsonLiteKind.Array:
                writer.WriteStartArray();
                foreach (var item in items) item.WriteTo(writer);
                writer.WriteEndArray();
                break;
            default:
                writer.WriteStartObject();
                foreach (var member in members)
                {
                    writer.WritePropertyName(member.Key);
                    member.Value.WriteTo(writer);
                }
                writer.WriteEndObject();
                break;
        }
    }

    public string ToJsonString() => JsonCodec<JsonLiteValue>.Serialize(this);

    public override string ToString() => ToJsonString();

    public bool Equals(JsonLiteValue? other)
    {
        if (ReferenceEquals(this, other)) return true;
        // Null, True and False are the only values of their kinds, so two of them are equal only as the same instance.
        if (other is null || kind != other.kind || kind is JsonLiteKind.Null or JsonLiteKind.Bool) return false;
        RuntimeHelpers.EnsureSufficientExecutionStack();
        switch (kind)
        {
            case JsonLiteKind.String: return string.Equals(text, other.text, StringComparison.Ordinal);
            case JsonLiteKind.Number: return Key.Equals(other.Key);
            case JsonLiteKind.Array:
                if (items.Length != other.items.Length) return false;
                for (var i = 0; i < items.Length; i++)
                    if (!items[i].Equals(other.items[i])) return false;
                return true;
            default:
                return SameMembers(members, other.members);
        }
    }

    public override bool Equals(object? obj) => Equals(obj as JsonLiteValue);

    public override int GetHashCode()
    {
        if (hash != 0) return hash;
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var computed = kind switch
        {
            JsonLiteKind.Null => 1,
            JsonLiteKind.Bool => flag ? 3 : 2,
            JsonLiteKind.String => StringComparer.Ordinal.GetHashCode(text!),
            JsonLiteKind.Number => Key.GetHashCode(),
            JsonLiteKind.Array => ArrayHash(items),
            _ => ObjectHash(members),
        };
        hash = computed == 0 ? 1 : computed;
        return hash;
    }

    public static bool operator ==(JsonLiteValue? left, JsonLiteValue? right) =>
        left is null ? right is null : left.Equals(right);

    public static bool operator !=(JsonLiteValue? left, JsonLiteValue? right) => !(left == right);

    internal static JsonLiteValue ReadValue(ref Utf8JsonReader reader)
    {
        List<Frame>? frames = null;
        while (true)
        {
            JsonLiteValue? complete = null;
            switch (reader.TokenType)
            {
                case JsonTokenType.StartObject:
                case JsonTokenType.StartArray:
                    (frames ??= new List<Frame>()).Add(new Frame(reader.TokenType == JsonTokenType.StartObject));
                    break;
                case JsonTokenType.EndObject:
                case JsonTokenType.EndArray:
                    if (frames is null || frames.Count == 0) throw JsonLiteRead.Unexpected(ref reader, "a value");
                    complete = frames[frames.Count - 1].Build();
                    frames.RemoveAt(frames.Count - 1);
                    break;
                case JsonTokenType.PropertyName:
                    frames![frames.Count - 1].Name = JsonLiteRead.Text(ref reader);
                    break;
                case JsonTokenType.String:
                    complete = new JsonLiteValue(JsonLiteRead.Text(ref reader));
                    break;
                case JsonTokenType.Number:
                    complete = new JsonLiteValue(reader.HasValueSequence ? reader.ValueSequence.ToArray() : reader.ValueSpan.ToArray());
                    break;
                case JsonTokenType.True:
                    complete = True;
                    break;
                case JsonTokenType.False:
                    complete = False;
                    break;
                case JsonTokenType.Null:
                    complete = Null;
                    break;
                case JsonTokenType.Comment:
                    break;
                default:
                    throw JsonLiteRead.Unexpected(ref reader, "a value");
            }
            if (complete is not null)
            {
                if (frames is null || frames.Count == 0) return complete;
                frames[frames.Count - 1].Add(complete);
            }
            if (!reader.Read()) throw JsonLiteRead.Fail(ref reader, "The input ended inside a value.");
        }
    }

    private sealed class Frame(bool isObject)
    {
        private readonly List<JsonLiteValue>? items = isObject ? null : new List<JsonLiteValue>();
        private readonly List<KeyValuePair<string, JsonLiteValue>>? members = isObject ? new List<KeyValuePair<string, JsonLiteValue>>() : null;

        public string Name { get; set; } = "";

        public void Add(JsonLiteValue value)
        {
            if (members is not null) members.Add(new KeyValuePair<string, JsonLiteValue>(Name, value));
            else items!.Add(value);
        }

        public JsonLiteValue Build() => members is not null
            ? members.Count == 0 ? new JsonLiteValue(NoMembers) : new JsonLiteValue(members.ToArray())
            : items!.Count == 0 ? new JsonLiteValue(NoItems) : new JsonLiteValue(items.ToArray());
    }

    private static void WriteNumber(Utf8JsonWriter writer, byte[] utf8)
    {
        if (!writer.Options.Indented)
        {
            writer.WriteRawValue(utf8, skipInputValidation: true);
            return;
        }
        using var document = JsonDocument.Parse(utf8);
        document.RootElement.WriteTo(writer);
    }

    private Utf8JsonReader NumberReader()
    {
        var reader = new Utf8JsonReader(number);
        reader.Read();
        return reader;
    }

    private static JsonLiteValue FromWriter(Action<Utf8JsonWriter> write)
    {
        var buffer = new ArrayBufferWriter<byte>(32);
        using (var writer = new Utf8JsonWriter(buffer)) write(writer);
        return new JsonLiteValue(buffer.WrittenSpan.ToArray());
    }

    private static void RequireWellFormed(string text, string parameter)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (!char.IsSurrogate(text[i])) continue;
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                i++;
                continue;
            }
            throw new ArgumentException("The text holds a lone surrogate, which JSON text cannot carry.", parameter);
        }
    }

    private InvalidOperationException WrongKind(JsonLiteKind wanted) =>
        new($"The value is a JSON {Describe(kind)}, not {Article(wanted)} {Describe(wanted)}.");

    private Exception NotRepresentable(string type) => kind == JsonLiteKind.Number
        ? new FormatException($"The number {Encoding.UTF8.GetString(number!)} does not fit {type}.")
        : WrongKind(JsonLiteKind.Number);

    private static string Describe(JsonLiteKind kind) => kind switch
    {
        JsonLiteKind.Null => "null",
        JsonLiteKind.Bool => "boolean",
        JsonLiteKind.Number => "number",
        JsonLiteKind.String => "string",
        JsonLiteKind.Array => "array",
        _ => "object",
    };

    private static string Article(JsonLiteKind kind) => kind is JsonLiteKind.Array or JsonLiteKind.Object ? "an" : "a";

    private NumberKey Key => numberKey ??= NumberKey.From(number!);

    private static bool SameMembers(KeyValuePair<string, JsonLiteValue>[] left, KeyValuePair<string, JsonLiteValue>[] right)
    {
        if (left.Length != right.Length) return false;
        var inOrder = true;
        for (var i = 0; i < left.Length && inOrder; i++)
            inOrder = string.Equals(left[i].Key, right[i].Key, StringComparison.Ordinal) && left[i].Value.Equals(right[i].Value);
        if (inOrder) return true;
        var byName = new Dictionary<string, List<JsonLiteValue>>(StringComparer.Ordinal);
        foreach (var member in right)
        {
            if (!byName.TryGetValue(member.Key, out var values)) byName[member.Key] = values = new List<JsonLiteValue>();
            values.Add(member.Value);
        }
        var taken = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var member in left)
        {
            if (!byName.TryGetValue(member.Key, out var values)) return false;
            taken.TryGetValue(member.Key, out var at);
            if (at >= values.Count || !member.Value.Equals(values[at])) return false;
            taken[member.Key] = at + 1;
        }
        return true;
    }

    private static int ArrayHash(JsonLiteValue[] items)
    {
        var combined = new HashCode();
        combined.Add(items.Length);
        foreach (var item in items) combined.Add(item.GetHashCode());
        return combined.ToHashCode();
    }

    private static int ObjectHash(KeyValuePair<string, JsonLiteValue>[] members)
    {
        var sum = members.Length * 31;
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var member in members)
        {
            seen.TryGetValue(member.Key, out var at);
            seen[member.Key] = at + 1;
            sum = unchecked(sum + HashCode.Combine(StringComparer.Ordinal.GetHashCode(member.Key), at, member.Value.GetHashCode()));
        }
        return sum;
    }

    // A JSON number reduced to sign, significant digits and exponent, so 1, 1.0, 10e-1 and 0.1e1 are one key.
    private sealed record NumberKey(bool Negative, string Digits, BigInteger Exponent)
    {
        public static NumberKey From(byte[] utf8)
        {
            var at = 0;
            var negative = utf8[at] == (byte)'-';
            if (negative) at++;
            var digits = new StringBuilder();
            var fraction = 0;
            for (; at < utf8.Length && IsDigit(utf8[at]); at++) digits.Append((char)utf8[at]);
            if (at < utf8.Length && utf8[at] == (byte)'.')
                for (at++; at < utf8.Length && IsDigit(utf8[at]); at++, fraction++) digits.Append((char)utf8[at]);
            var exponent = BigInteger.Zero;
            if (at < utf8.Length)
                exponent = BigInteger.Parse(Encoding.ASCII.GetString(utf8, at + 1, utf8.Length - at - 1), NumberStyles.AllowLeadingSign,
                    CultureInfo.InvariantCulture);
            var text = digits.ToString().TrimStart('0');
            if (text.Length == 0) return new NumberKey(false, "0", BigInteger.Zero);
            var trimmed = text.TrimEnd('0');
            return new NumberKey(negative, trimmed, exponent - fraction + (text.Length - trimmed.Length));
        }

        private static bool IsDigit(byte b) => b >= (byte)'0' && b <= (byte)'9';
    }
}
