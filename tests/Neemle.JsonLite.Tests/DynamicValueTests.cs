using System.Buffers;
using System.Text;
using System.Text.Json;
using Neemle.JsonLite.Tests.Fixtures;
using Xunit;

namespace Neemle.JsonLite.Tests;

public sealed class DynamicValueTests
{
    private static readonly string[] Shapes =
    {
        "null", "true", "false", "0", "-0", "1", "-1", "1.0", "1.50", "0.1e1", "10e-1", "1E+2", "1e400", "-1.5e-300",
        "123456789012345678901234567890.123456789", "\"\"", "\"x\"", "\"\\u0041\\n\\t\\\"\\\\/\"", "\"<&>'\"", "\"\u00e9\u4e2d\"",
        "\"\\ud83d\\ude00\"", "[]", "{}", "[1,\"a\",[true,null],{}]", "{\"a\":1,\"b\":[1.50,{\"c\":null}],\"a\":2}",
        "{\"z\":1,\"a\":{\"y\":[[],[{}]],\"x\":\"\\u00e9\"}}", "  {\"a\" : [ 1 , 2 ] }  ", "{\"\\u0061\":1}",
    };

    [Fact]
    public void A_dynamic_value_writes_the_bytes_System_Text_Json_writes_for_the_JsonElement_read_from_the_same_input()
    {
        var failures = new List<string>();
        foreach (var input in Shapes)
        {
            var expected = JsonSerializer.Serialize(JsonSerializer.Deserialize<JsonElement>(input, Mirror.StjDefault), Mirror.StjDefault);
            var value = JsonLiteValue.Parse(input);
            if (value.ToJsonString() != expected) failures.Add($"{input}: STJ wrote {expected} and json.lite wrote {value}");
            if (Encoding.UTF8.GetString(JsonCodec<JsonLiteValue>.SerializeToUtf8Bytes(value)) != expected)
                failures.Add($"{input}: the byte overload disagrees");
            if (JsonLiteValue.Parse(Encoding.UTF8.GetBytes(input)).ToJsonString() != expected)
                failures.Add($"{input}: reading the UTF-8 bytes disagrees");
        }
        Mirror.AssertNone(failures);
    }

    [Fact]
    public void Indented_output_matches_the_JsonElement_written_to_the_same_writer()
    {
        foreach (var input in Shapes)
        {
            var options = new JsonWriterOptions { Indented = true };
            Assert.Equal(Indented(w => JsonDocument.Parse(input).RootElement.WriteTo(w), options),
                Indented(w => JsonLiteValue.Parse(input).WriteTo(w), options));
        }
    }

    [Fact]
    public void A_dynamic_value_accepts_and_refuses_what_System_Text_Json_accepts_and_refuses_as_a_JsonElement()
    {
        var failures = new List<string>();
        var before = Mirror.Compared;
        foreach (var shape in Shapes)
            foreach (var input in Corpus(shape))
                Mirror.Compare<JsonLiteValue, JsonElement>(Mirror.Utf8(input), input, failures, strictText: true);
        var holder = JsonSerializer.Serialize(Samples.DynamicReference(), Mirror.StjDefault);
        foreach (var input in DifferentialTests.Mutations(holder).Distinct(StringComparer.Ordinal))
        {
            Mirror.Compare<DynamicHolder, DynamicReference>(Mirror.Utf8(input), input, failures, strictText: true);
            Mirror.Compare<Dictionary<string, JsonLiteValue>, Dictionary<string, JsonElement>>(Mirror.Utf8(input), input, failures, strictText: true);
            Mirror.Compare<List<JsonLiteValue>, List<JsonElement>>(Mirror.Utf8(input), input, failures, strictText: true);
        }
        Assert.True(Mirror.Compared - before > 5000, $"only {Mirror.Compared - before} comparisons ran");
        Mirror.AssertNone(failures);
    }

    [Fact]
    public void As_a_member_a_dictionary_value_and_a_list_item_it_writes_what_JsonElement_writes_in_the_same_places()
    {
        var reference = JsonSerializer.Serialize(Samples.DynamicReference(), Mirror.StjDefault);
        var lite = JsonCodec<DynamicHolder>.Deserialize(reference);
        Assert.Equal(reference, JsonCodec<DynamicHolder>.Serialize(lite));
        Assert.Equal("1.50", lite.Fields!["price"].GetNumberText());
        Assert.Equal(1.5m, lite.Fields["price"].GetDecimal());
        Assert.Equal("eq", lite.Terms![2]["op"]!.GetString());
        Assert.True(lite.Terms[2]["value"]!.IsNull);
        Assert.Null(lite.Terms[2]["missing"]);
    }

    [Fact]
    public void Absent_null_and_a_value_are_three_states_of_a_dynamic_member()
    {
        var absent = JsonCodec<DynamicHolder>.Deserialize("{}");
        var nulled = JsonCodec<DynamicHolder>.Deserialize("{\"value\":null}");
        var valued = JsonCodec<DynamicHolder>.Deserialize("{\"value\":[null]}");
        Assert.Null(absent.Value);
        Assert.NotNull(nulled.Value);
        Assert.True(nulled.Value!.IsNull);
        Assert.Equal(JsonLiteKind.Array, valued.Value!.Kind);
        Assert.Same(JsonLiteValue.Null, valued.Value[0]);
        var list = JsonCodec<List<JsonLiteValue>>.Deserialize("[null,1]");
        Assert.Same(JsonLiteValue.Null, list[0]);
        Assert.Equal("{\"value\":null,\"fields\":null,\"terms\":null,\"name\":null}", JsonCodec<DynamicHolder>.Serialize(absent));
    }

    [Fact]
    public void Equality_is_JsonElement_DeepEquals_and_equal_values_hash_alike()
    {
        var random = new Random(20261129);
        var pool = Shapes.Concat(new[]
        {
            "1", "1.0", "100", "1e2", "1E2", "0.01e4", "-0", "0", "0.0", "-0.0e5", "2", "{\"a\":1,\"b\":2}", "{\"b\":2,\"a\":1}",
            "{\"b\":2.0,\"a\":1e0}", "{\"a\":1,\"a\":2}", "{\"a\":2,\"a\":1}", "{\"a\":1,\"a\":1,\"b\":1}", "{\"a\":1,\"b\":1,\"b\":1}",
            "[1,2]", "[2,1]", "[1.0,2e0]", "\"\\u0061\"", "\"a\"",
        }).ToArray();
        var pairs = pool.SelectMany(left => pool.Select(right => (left, right))).ToList();
        for (var i = 0; i < 4000; i++)
        {
            var left = Compose(random, pool, 0);
            pairs.Add((left, random.Next(3) == 0 ? left : Compose(random, pool, 0)));
        }
        var failures = new List<string>();
        foreach (var (left, right) in pairs)
        {
            using var a = JsonDocument.Parse(left);
            using var b = JsonDocument.Parse(right);
            var expected = JsonElement.DeepEquals(a.RootElement, b.RootElement);
            var x = JsonLiteValue.Parse(left);
            var y = JsonLiteValue.Parse(right);
            if (x.Equals(y) != expected || (x == y) != expected || x.Equals((object)y) != expected)
                failures.Add($"{left} vs {right}: DeepEquals says {expected}");
            if (expected && x.GetHashCode() != y.GetHashCode()) failures.Add($"{left} and {right} are equal and hash differently");
        }
        Mirror.AssertNone(failures);
        Assert.False(JsonLiteValue.Null == null);
        Assert.True((JsonLiteValue?)null == null);
    }

    [Fact]
    public void Number_accessors_read_as_JsonElement_reads_the_same_number()
    {
        var numbers = new[]
        {
            "0", "-0", "1", "-1", "1.5", "1.50", "1e2", "1E+2", "2147483647", "2147483648", "-2147483649", "9223372036854775807",
            "9223372036854775808", "79228162514264337593543950335", "79228162514264337593543950336", "1e400", "1e-400",
            "0.1234567890123456789012345678901", "-1.5e-300", "3.0", "123456789012345678901234567890",
        };
        foreach (var text in numbers)
        {
            using var document = JsonDocument.Parse(text);
            var element = document.RootElement;
            var value = JsonLiteValue.NumberFromText(text);
            Assert.Equal(text, value.GetNumberText());
            Assert.Equal((element.TryGetInt32(out var i32), i32), (value.TryGetInt32(out var l32), l32));
            Assert.Equal((element.TryGetInt64(out var i64), i64), (value.TryGetInt64(out var l64), l64));
            Assert.Equal((element.TryGetDouble(out var f64), f64), (value.TryGetDouble(out var d64), d64));
            Assert.Equal((element.TryGetDecimal(out var m), m), (value.TryGetDecimal(out var n), n));
            if (!element.TryGetInt32(out _)) Assert.Throws<FormatException>(() => value.GetInt32());
        }
    }

    [Fact]
    public void Built_values_write_what_Utf8JsonWriter_writes_and_refuse_what_JSON_cannot_hold()
    {
        Assert.Equal(Written(w => w.WriteNumberValue(1.10m)), JsonLiteValue.Number(1.10m).ToJsonString());
        Assert.Equal(Written(w => w.WriteNumberValue(0.1 + 0.2)), JsonLiteValue.Number(0.1 + 0.2).ToJsonString());
        Assert.Equal(Written(w => w.WriteNumberValue(long.MinValue)), JsonLiteValue.Number(long.MinValue).ToJsonString());
        Assert.Equal(Written(w => w.WriteNumberValue(ulong.MaxValue)), JsonLiteValue.Number(ulong.MaxValue).ToJsonString());
        Assert.Equal("-7", JsonLiteValue.Number(-7).ToJsonString());
        Assert.Throws<ArgumentOutOfRangeException>(() => JsonLiteValue.Number(double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => JsonLiteValue.Number(double.PositiveInfinity));
        foreach (var bad in new[] { "", " 1", "1 ", "01", "1.", ".5", "+1", "1e", "NaN", "0x10", "1,2", "\"1\"", "[1]", "1 2" })
            Assert.Throws<FormatException>(() => JsonLiteValue.NumberFromText(bad));
        Assert.Throws<ArgumentException>(() => JsonLiteValue.String("a\ud800"));
        Assert.Throws<ArgumentException>(() => JsonLiteValue.Object(("\udc00", JsonLiteValue.Null)));
        Assert.Same(JsonLiteValue.Null, JsonLiteValue.String(null));

        JsonLiteValue built = JsonLiteValue.Object(
            ("name", "Ada"), ("age", 36), ("ratio", 0.5), ("price", 12.30m), ("ok", true), ("none", null),
            ("tags", JsonLiteValue.Array("a", 1, false, null)), ("big", 9_007_199_254_740_993L));
        Assert.Equal("{\"name\":\"Ada\",\"age\":36,\"ratio\":0.5,\"price\":12.30,\"ok\":true,\"none\":null,\"tags\":[\"a\",1,false,null],\"big\":9007199254740993}",
            built.ToString());
        Assert.Equal(built, JsonLiteValue.Parse(built.ToJsonString()));
    }

    [Fact]
    public void Accessors_answer_for_their_own_kind_and_refuse_the_others()
    {
        var value = JsonLiteValue.Parse("{\"s\":\"x\",\"n\":2,\"b\":true,\"a\":[1,2],\"o\":{},\"d\":1,\"d\":2}");
        Assert.Equal(JsonLiteKind.Object, value.Kind);
        Assert.Equal(7, value.Count);
        Assert.Equal("x", value["s"]!.GetString());
        Assert.Equal(2, value["n"]!.GetInt32());
        Assert.True(value["b"]!.GetBool());
        Assert.Equal(2, value["a"]!.Count);
        Assert.Equal(2L, value["a"]![1].GetInt64());
        Assert.Empty(value["o"]!.Properties);
        Assert.Null(value["missing"]);
        using (var document = JsonDocument.Parse(value.ToJsonString()))
            Assert.Equal(document.RootElement.GetProperty("d").GetInt32(), value["d"]!.GetInt32());
        Assert.True(value.TryGetProperty("d", out var last) && last.GetInt32() == 2);
        Assert.False(value.TryGetProperty("missing", out var none) || !none.IsNull);
        Assert.Equal(new[] { "s", "n", "b", "a", "o", "d", "d" }, value.Properties.Select(p => p.Key));

        Assert.False(value.TryGetString(out _));
        Assert.False(value.TryGetBool(out _));
        Assert.False(value.TryGetDecimal(out _));
        Assert.False(value.TryGetArray(out _));
        Assert.False(value["s"]!.TryGetObject(out _));
        Assert.False(value["s"]!.TryGetProperty("x", out _));
        Assert.Throws<InvalidOperationException>(() => value.GetString());
        Assert.Throws<InvalidOperationException>(() => value.GetNumberText());
        Assert.Throws<InvalidOperationException>(() => value.GetDecimal());
        Assert.Throws<InvalidOperationException>(() => value[0]);
        Assert.Throws<InvalidOperationException>(() => value["s"]!["x"]);
        Assert.Throws<InvalidOperationException>(() => value["s"]!.Count);
        Assert.Throws<InvalidOperationException>(() => value["s"]!.Items);
        Assert.Throws<ArgumentOutOfRangeException>(() => value["a"]![2]);
        Assert.True(value["a"]!.TryGetArray(out var items) && items.Count == 2);
        Assert.Throws<NotSupportedException>(() => ((IList<JsonLiteValue>)items).Add(JsonLiteValue.Null));
    }

    [Fact]
    public void Reading_from_a_caller_owned_reader_leaves_it_on_the_last_token_of_the_value()
    {
        var bytes = Encoding.UTF8.GetBytes("[{\"a\":[1,{}]},7,\"s\"]");
        var reader = new Utf8JsonReader(bytes);
        reader.Read();
        reader.Read();
        var first = JsonLiteValue.Read(ref reader);
        Assert.Equal(JsonTokenType.EndObject, reader.TokenType);
        reader.Read();
        Assert.Equal(7, JsonLiteValue.Read(ref reader).GetInt32());
        Assert.Equal(JsonTokenType.Number, reader.TokenType);
        reader.Read();
        Assert.Equal("s", JsonCodec<JsonLiteValue>.Read(ref reader).GetString());
        Assert.Equal("{\"a\":[1,{}]}", first.ToJsonString());
        var empty = new Utf8JsonReader(Array.Empty<byte>());
        try
        {
            JsonLiteValue.Read(ref empty);
            Assert.Fail("an empty input was read");
        }
        catch (JsonException)
        {
        }
    }

    [Fact]
    public void The_codec_of_the_dynamic_value_is_built_into_the_runtime()
    {
        Assert.True(JsonCodec<JsonLiteValue>.IsRegistered);
        Assert.Equal("[1,2]", JsonCodec.Write(JsonCodec.Read<JsonLiteValue>("[ 1 , 2 ]")));
        Assert.ThrowsAny<JsonException>(() => JsonLiteValue.Parse("[1] [2]"));
        Assert.ThrowsAny<JsonException>(() => JsonLiteValue.Parse(""));
    }

    [Fact]
    public void Nesting_is_bounded_where_System_Text_Json_bounds_a_JsonElement()
    {
        var failures = new List<string>();
        for (var depth = 60; depth <= 70; depth++)
        {
            var input = new string('[', depth) + new string(']', depth);
            Mirror.Compare<JsonLiteValue, JsonElement>(Mirror.Utf8(input), "depth " + depth, failures);
        }
        Mirror.AssertNone(failures);
        Assert.Equal(new string('[', 60) + new string(']', 60), JsonLiteValue.Parse(new string('[', 60) + new string(']', 60)).ToJsonString());
        Assert.ThrowsAny<JsonException>(() => JsonLiteValue.Parse(new string('[', 70) + new string(']', 70)));
    }

    // JsonNode, which the mutations are built with, refuses an object with a repeated name; the mutations made before it
    // reached one are kept.
    private static List<string> Corpus(string shape)
    {
        var inputs = new List<string> { shape };
        try
        {
            foreach (var input in DifferentialTests.Mutations(shape)) inputs.Add(input);
        }
        catch (ArgumentException)
        {
        }
        return inputs.Distinct(StringComparer.Ordinal).ToList();
    }

    private static string Compose(Random random, string[] pool, int depth)
    {
        var pick = random.Next(depth >= 2 ? 1 : 4);
        if (pick == 0) return pool[random.Next(pool.Length)];
        if (pick == 1)
            return "[" + string.Join(",", Enumerable.Range(0, random.Next(3)).Select(_ => Compose(random, pool, depth + 1))) + "]";
        var names = new[] { "a", "b", "c" };
        return "{" + string.Join(",", Enumerable.Range(0, random.Next(4))
            .Select(_ => "\"" + names[random.Next(names.Length)] + "\":" + Compose(random, pool, depth + 1))) + "}";
    }

    private static string Indented(Action<Utf8JsonWriter> write, JsonWriterOptions options)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, options))
        {
            writer.WriteStartArray();
            write(writer);
            write(writer);
            writer.WriteEndArray();
        }
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static string Written(Action<Utf8JsonWriter> write)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer)) write(writer);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }
}
