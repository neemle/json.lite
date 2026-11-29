using System.Buffers;
using System.Text;
using System.Text.Json;
using Neemle.JsonLite.Tests.Fixtures;
using Xunit;

namespace Neemle.JsonLite.Tests;

// The edges of the runtime helpers that the generated codecs and JsonLiteValue reach only on unusual input: a reader
// over a partial buffer, a value split across buffer segments, a token of the wrong kind.
public sealed class RuntimeEdgeTests
{
    private delegate void OnReader(ref Utf8JsonReader reader);

    private sealed class NeverRooted
    {
        public int A { get; set; }
    }

    [Fact]
    public void A_caller_owned_reader_over_a_buffer_without_a_token_is_refused()
    {
        Assert.Throws<JsonLiteException>(() => On("", (ref Utf8JsonReader r) => JsonCodec<Person>.Read(ref r), final: false, reads: 0));
        Assert.Throws<JsonLiteException>(() => On("", (ref Utf8JsonReader r) => JsonLiteValue.Read(ref r), final: false, reads: 0));
    }

    [Fact]
    public void Reading_a_type_without_a_codec_is_refused_with_the_fix_in_the_message()
    {
        var error = Assert.Throws<InvalidOperationException>(() => JsonCodec<NeverRooted>.Deserialize("{}"));
        Assert.Contains("JsonLiteRoot", error.Message);
    }

    [Fact]
    public void Empty_input_and_a_second_value_are_refused_by_the_reader()
    {
        Assert.ThrowsAny<JsonException>(() => JsonCodec<Person>.Deserialize(" "));
        Assert.ThrowsAny<JsonException>(() => JsonCodec<int[]>.Deserialize("[] []"));
    }

    [Fact]
    public void The_attributes_carry_their_arguments_at_run_time()
    {
        Assert.Equal("x", new JsonLiteNameAttribute("x").Name);
        Assert.Equal(JsonLiteIgnoreCondition.Always, new JsonLiteIgnoreAttribute().Condition);
        Assert.Equal(JsonLiteIgnoreCondition.WhenWritingNull, new JsonLiteIgnoreAttribute(JsonLiteIgnoreCondition.WhenWritingNull).Condition);
        Assert.Null(new JsonLiteRootAttribute().Type);
        Assert.Equal(typeof(int), new JsonLiteRootAttribute(typeof(int)).Type);
        var inner = new FormatException();
        Assert.Same(inner, new JsonLiteException("m", inner).InnerException);
        Assert.Equal(2, new JsonLiteNames("a", "b").Count);
    }

    [Fact]
    public void Null_is_told_from_other_tokens()
    {
        Assert.True(On("null", (ref Utf8JsonReader r) => JsonLiteRead.IsNull(ref r)));
        Assert.False(On("0", (ref Utf8JsonReader r) => JsonLiteRead.IsNull(ref r)));
    }

    [Fact]
    public void Skipping_or_entering_a_value_the_buffer_does_not_hold_is_refused()
    {
        Assert.Throws<JsonLiteException>(() => On("{\"a\":[1,", (ref Utf8JsonReader r) => JsonLiteRead.Skip(ref r), final: false, reads: 2));
        Assert.Throws<JsonLiteException>(() => On("{\"a\":", (ref Utf8JsonReader r) => JsonLiteRead.Value(ref r), final: false, reads: 2));
        Assert.Throws<JsonLiteException>(() => On("[1,", (ref Utf8JsonReader r) => JsonLiteValue.Read(ref r), final: false, reads: 0));
    }

    [Fact]
    public void Numbers_take_their_full_range_and_a_decimal_beyond_it_is_refused()
    {
        Assert.Equal(float.PositiveInfinity, On("1e40", (ref Utf8JsonReader r) => JsonLiteRead.Single(ref r, JsonLiteReadOptions.Default)));
        Assert.Equal(double.PositiveInfinity, On("1e400", (ref Utf8JsonReader r) => JsonLiteRead.Double(ref r, JsonLiteReadOptions.Default)));
        var error = Assert.Throws<JsonLiteException>(() => On("1e40", (ref Utf8JsonReader r) => JsonLiteRead.Decimal(ref r, JsonLiteReadOptions.Default)));
        Assert.Contains("does not fit Decimal", error.Message);
    }

    [Theory]
    [InlineData("2024-ab-01")]
    [InlineData("2024-01-ab")]
    [InlineData("20/4-01-01")]
    [InlineData("20a4-01-01")]
    public void A_date_with_a_part_that_is_not_digits_is_refused(string text) =>
        Assert.Throws<JsonLiteException>(() => On("\"" + text + "\"", (ref Utf8JsonReader r) => JsonLiteRead.DateOnly(ref r, JsonLiteReadOptions.Default)));

    [Theory]
    [InlineData("+01:00")]
    [InlineData("a1:00")]
    public void A_duration_that_does_not_start_with_a_sign_or_a_digit_is_refused(string text) =>
        Assert.Throws<JsonLiteException>(() => On("\"" + text + "\"", (ref Utf8JsonReader r) => JsonLiteRead.TimeSpan(ref r, JsonLiteReadOptions.Default)));

    [Fact]
    public void A_negative_duration_is_read()
    {
        Assert.Equal(System.TimeSpan.FromHours(-1), On("\"-01:00:00\"", (ref Utf8JsonReader r) => JsonLiteRead.TimeSpan(ref r, JsonLiteReadOptions.Default)));
    }

    [Fact]
    public void Values_split_across_buffer_segments_are_read_whole()
    {
        Assert.Equal(new DateOnly(2024, 1, 2), OnSegments("\"2024-01-02\"", (ref Utf8JsonReader r) => JsonLiteRead.DateOnly(ref r, JsonLiteReadOptions.Default)));
        Assert.Equal("12345", OnSegments("12345", (ref Utf8JsonReader r) => JsonLiteValue.Read(ref r)).GetNumberText());
    }

    [Theory]
    [InlineData("{", "an object")]
    [InlineData("[", "an array")]
    [InlineData("\"s\"", "a string")]
    [InlineData("1", "a number")]
    [InlineData("true", "a boolean")]
    [InlineData("false", "a boolean")]
    [InlineData("null", "null")]
    public void An_unexpected_token_is_named_in_the_message(string json, string described) =>
        Assert.Contains("but found " + described + ".",
            On(json, (ref Utf8JsonReader r) => JsonLiteRead.Unexpected(ref r, "something")).Message);

    [Fact]
    public void A_dynamic_value_does_not_start_on_no_token_or_on_the_end_of_a_container()
    {
        var none = Assert.Throws<JsonLiteException>(() => On("1", (ref Utf8JsonReader r) => JsonLiteRead.Dynamic(ref r, JsonLiteReadOptions.Default), reads: 0));
        Assert.Contains("but found None.", none.Message);
        var end = Assert.Throws<JsonLiteException>(() => On("[1]", (ref Utf8JsonReader r) => JsonLiteValue.Read(ref r), reads: 3));
        Assert.Contains("but found EndArray.", end.Message);
    }

    [Fact]
    public void A_dynamic_value_of_the_wrong_kind_says_what_it_is()
    {
        Assert.Contains("JSON boolean, not a string", Assert.Throws<InvalidOperationException>(() => JsonLiteValue.True.GetString()).Message);
        Assert.Contains("JSON number, not a string", Assert.Throws<InvalidOperationException>(() => JsonLiteValue.Number(1).GetString()).Message);
        Assert.Contains("JSON string, not a boolean", Assert.Throws<InvalidOperationException>(() => JsonLiteValue.String("x").GetBool()).Message);
        Assert.Contains("not an array", Assert.Throws<InvalidOperationException>(() => JsonLiteValue.Null.Items).Message);
        Assert.Contains("not an object", Assert.Throws<InvalidOperationException>(() => JsonLiteValue.Null.Properties).Message);
        Assert.Throws<InvalidOperationException>(() => JsonLiteValue.Null.GetDouble());
        Assert.Throws<FormatException>(() => JsonLiteValue.NumberFromText("1e400").GetInt64());
        Assert.False(JsonLiteValue.Null.TryGetInt32(out _));
        Assert.False(JsonLiteValue.Null.TryGetInt64(out _));
        Assert.False(JsonLiteValue.Null.TryGetDouble(out _));
        Assert.Equal(1.5, JsonLiteValue.NumberFromText("1.5").GetDouble());
        Assert.Equal(2, JsonLiteValue.Parse("[1,2]").Items.Count);
    }

    [Fact]
    public void Inequality_is_the_negation_of_equality()
    {
        Assert.True(JsonLiteValue.Number(1) != JsonLiteValue.Number(2));
        Assert.False(JsonLiteValue.Parse("[1.0]") != JsonLiteValue.Parse("[1]"));
        Assert.True(JsonLiteValue.Null == JsonLiteValue.Parse("null"));
    }

    [Fact]
    public void A_lone_surrogate_is_refused()
    {
        Assert.Throws<ArgumentException>(() => JsonLiteValue.String("\ud800"));
        Assert.Throws<ArgumentException>(() => JsonLiteValue.String("\ud800a"));
        Assert.Throws<ArgumentException>(() => JsonLiteValue.String("\udc00"));
        Assert.Equal("\ud83d\ude00", JsonLiteValue.String("\ud83d\ude00").GetString());
    }

    private delegate T OnReader<out T>(ref Utf8JsonReader reader);

    private static T On<T>(string json, OnReader<T> act, bool final = true, int reads = 1)
    {
        var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(json), final, default);
        for (var i = 0; i < reads; i++) reader.Read();
        return act(ref reader);
    }

    private static void On(string json, OnReader act, bool final = true, int reads = 1)
    {
        var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(json), final, default);
        for (var i = 0; i < reads; i++) reader.Read();
        act(ref reader);
    }

    private static T OnSegments<T>(string json, OnReader<T> act)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        var first = new Chunk(bytes.AsMemory(0, 3));
        var last = first.Append(bytes.AsMemory(3));
        var reader = new Utf8JsonReader(new ReadOnlySequence<byte>(first, 0, last, last.Memory.Length));
        reader.Read();
        Assert.True(reader.HasValueSequence);
        return act(ref reader);
    }

    private sealed class Chunk : ReadOnlySequenceSegment<byte>
    {
        public Chunk(ReadOnlyMemory<byte> memory) => Memory = memory;

        public Chunk Append(ReadOnlyMemory<byte> memory)
        {
            var next = new Chunk(memory) { RunningIndex = RunningIndex + Memory.Length };
            Next = next;
            return next;
        }
    }
}
