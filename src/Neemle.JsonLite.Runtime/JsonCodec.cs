using System;
using System.Buffers;
using System.Text.Json;

namespace Neemle.JsonLite;

public static class JsonCodec<T>
{
    private static Slot? slot = BuiltIn();

    public static bool IsRegistered => System.Threading.Volatile.Read(ref slot) is not null;

    public static void Register(JsonWriteHandler<T> write, JsonReadHandler<T> read)
    {
        ArgumentNullException.ThrowIfNull(write);
        ArgumentNullException.ThrowIfNull(read);
        System.Threading.Interlocked.CompareExchange(ref slot, new Slot(write, read), null);
    }

    public static void Write(Utf8JsonWriter writer, T value)
    {
        ArgumentNullException.ThrowIfNull(writer);
        Writer(writer, value);
    }

    public static T Read(ref Utf8JsonReader reader, JsonLiteReadOptions? options = null)
    {
        var read = Reader;
        if (reader.TokenType == JsonTokenType.None && !reader.Read())
            throw JsonLiteRead.Fail(ref reader, "The input does not contain any JSON tokens.");
        return read(ref reader, options ?? JsonLiteReadOptions.Default);
    }

    public static string Serialize(T value) => System.Text.Encoding.UTF8.GetString(SerializeToUtf8Bytes(value));

    public static byte[] SerializeToUtf8Bytes(T value)
    {
        var write = Writer;
        var buffer = new ArrayBufferWriter<byte>(256);
        using (var json = new Utf8JsonWriter(buffer, JsonLiteWrite.DefaultWriterOptions))
        {
            write(json, value);
        }
        return buffer.WrittenSpan.ToArray();
    }

    public static T Deserialize(string json, JsonLiteReadOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(json);
        return Deserialize(System.Text.Encoding.UTF8.GetBytes(json), options);
    }

    public static T Deserialize(ReadOnlySpan<byte> utf8Json, JsonLiteReadOptions? options = null)
    {
        var read = Reader;
        // A reader over a final block refuses input without a token and anything after the value by itself, so the first
        // read always finds a token and the last one always finds the end.
        var json = new Utf8JsonReader(utf8Json, JsonLiteRead.DefaultReaderOptions);
        json.Read();
        var value = read(ref json, options ?? JsonLiteReadOptions.Default);
        json.Read();
        return value;
    }

    private static JsonWriteHandler<T> Writer => (System.Threading.Volatile.Read(ref slot) ?? throw Missing()).Write;

    private static JsonReadHandler<T> Reader => (System.Threading.Volatile.Read(ref slot) ?? throw Missing()).Read;

    private sealed record Slot(JsonWriteHandler<T> Write, JsonReadHandler<T> Read);

    private static Slot? BuiltIn() => typeof(T) == typeof(JsonLiteValue)
        ? (Slot)(object)new JsonCodec<JsonLiteValue>.Slot(JsonLiteWrite.Dynamic, JsonLiteRead.Dynamic)
        : null;

    private static InvalidOperationException Missing() => new(
        $"No json.lite codec is registered for {typeof(T)}. Name it as a root with [Neemle.JsonLite.JsonLiteRoot] on the type "
        + "or [assembly: Neemle.JsonLite.JsonLiteRoot(typeof(...))], or reach it from a root, in the assembly that declares or uses it.");
}

public static class JsonCodec
{
    public static string Write<T>(T value) => JsonCodec<T>.Serialize(value);

    public static T Read<T>(string json) => JsonCodec<T>.Deserialize(json);
}
