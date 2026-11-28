using System.Text.Json;
using Neemle.JsonLite.Tests.Fixtures;
using Xunit;

namespace Neemle.JsonLite.Tests;

public sealed class RuntimeTests
{
    private sealed class NeverRooted
    {
        public int A { get; set; }
    }

    [Fact]
    public void A_type_without_a_codec_is_refused_with_the_fix_in_the_message()
    {
        var error = Assert.Throws<InvalidOperationException>(() => JsonCodec<NeverRooted>.Serialize(new NeverRooted()));
        Assert.Contains("JsonLiteRoot", error.Message);
        Assert.False(JsonCodec<NeverRooted>.IsRegistered);
    }

    [Fact]
    public void The_first_registration_wins()
    {
        Assert.True(JsonCodec<Person>.IsRegistered);
        JsonCodec<Person>.Register((w, _) => w.WriteStringValue("replaced"), (ref Utf8JsonReader _, JsonLiteReadOptions _) => null!);
        Assert.StartsWith("{", JsonCodec<Person>.Serialize(Samples.Person()));
    }

    [Fact]
    public void The_non_generic_facade_is_the_generic_codec()
    {
        var text = JsonCodec.Write(Samples.Person());
        Assert.Equal(JsonCodec<Person>.Serialize(Samples.Person()), text);
        Assert.Equal("Ada", JsonCodec.Read<Person>(text).Name);
    }

    [Fact]
    public void Reading_through_a_caller_owned_reader_leaves_it_on_the_last_token()
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes("""[{"name":"A","age":1,"tags":[]},{"name":"B","age":2,"tags":["x"]}]""");
        var reader = new Utf8JsonReader(bytes);
        reader.Read();
        reader.Read();
        var first = JsonCodec<Person>.Read(ref reader);
        Assert.Equal(JsonTokenType.EndObject, reader.TokenType);
        reader.Read();
        var second = JsonCodec<Person>.Read(ref reader);
        Assert.Equal(("A", "B"), (first.Name, second.Name));
        reader.Read();
        Assert.Equal(JsonTokenType.EndArray, reader.TokenType);
    }

    [Fact]
    public void Writing_through_a_caller_owned_writer_writes_one_value()
    {
        var buffer = new System.Buffers.ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartArray();
            JsonCodec<Color>.Write(writer, Color.Blue);
            JsonCodec<Mood>.Write(writer, Mood.Sad);
            writer.WriteEndArray();
        }
        Assert.Equal("""[5,"Sad"]""", System.Text.Encoding.UTF8.GetString(buffer.WrittenSpan));
    }

    [Fact]
    public void Every_refusal_is_a_JsonException()
    {
        foreach (var input in new[] { "", "{", "{\"name\":1}", "{\"age\":\"x\"}", "[]", "{} {}", "{\"tags\":[1]}" })
            Assert.ThrowsAny<JsonException>(() => JsonCodec<Person>.Deserialize(input));
        Assert.IsType<JsonLiteException>(Record.Exception(() => JsonCodec<WithRequired>.Deserialize("{\"count\":1}")));
    }

    [Theory]
    [InlineData("Name")]
    [InlineData("URLValue")]
    [InlineData("ID")]
    [InlineData("IOStream")]
    [InlineData("A")]
    [InlineData("already")]
    [InlineData("ABC DEF")]
    [InlineData("Ünïcode")]
    [InlineData("X1Y")]
    [InlineData("_Under")]
    [InlineData("HTMLParser2")]
    public void Camel_case_matches_the_serializer_policy(string name) =>
        Assert.Equal(JsonNamingPolicy.CamelCase.ConvertName(name), Emit.CamelCase.Convert(name));
}
