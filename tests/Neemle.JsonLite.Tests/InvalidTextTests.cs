using System.Text;
using System.Text.Json;
using Neemle.JsonLite.Tests.Fixtures;
using Xunit;

namespace Neemle.JsonLite.Tests;

public sealed class InvalidTextTests
{
    private static readonly byte[][] Breakers =
    {
        new byte[] { 0xFF },
        new byte[] { 0xC3, 0x28 },
        new byte[] { 0xED, 0xA0, 0x80 },
        new byte[] { 0xE2, 0x82 },
        Encoding.ASCII.GetBytes("\\uD800"),
        Encoding.ASCII.GetBytes("\\uDC00x"),
    };

    [Fact]
    public void Invalid_UTF8_or_a_lone_surrogate_inside_any_string_is_refused_where_System_Text_Json_refuses_it()
    {
        var failures = new List<string>();
        var before = Mirror.Compared;
        Each<Person, Person>(Samples.Person(), failures);
        Each<Primitives, Primitives>(Samples.Primitives(), failures);
        Each<Collections, Collections>(Samples.Collections(), failures);
        Each<Renamed, Renamed>(Samples.Renamed(), failures);
        Each<Temporal, Temporal>(Samples.Temporal(), failures);
        Each<StrictSettable, StrictSettable>(Samples.StrictSettable(), failures);
        Each<WithElement, WithElement>(Samples.WithElement(), failures);
        Each<LiteTagged, StjTagged>(new StjTagged(1, Shade.DarkBlue) { Note = "n", Code = "c" }, failures);
        Each<DynamicHolder, DynamicReference>(JsonSerializer.Deserialize<DynamicReference>(
            "{\"value\":{\"k\":[\"v\"]},\"fields\":{\"f\":\"x\"},\"terms\":[\"t\",{\"o\":\"p\"}],\"name\":\"n\"}", Mirror.StjDefault)!,
            failures, strictText: true);
        Assert.True(Mirror.Compared - before > 1000, $"only {Mirror.Compared - before} comparisons ran");
        Mirror.AssertNone(failures);
    }

    [Fact]
    public void A_string_member_holding_invalid_UTF8_is_a_JsonLiteException_and_not_an_InvalidOperationException()
    {
        var input = Encoding.UTF8.GetBytes("{\"name\":\"a\",\"age\":1,\"tags\":[]}");
        var broken = input[..9].Concat(new byte[] { 0xFF }).Concat(input[10..]).ToArray();
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<Person>(broken, Mirror.StjDefault));
        Assert.IsType<JsonLiteException>(Record.Exception(() => JsonCodec<Person>.Deserialize(broken)));
        Assert.IsType<JsonLiteException>(Record.Exception(() => JsonCodec<Person>.Deserialize("{\"name\":\"\\uD800\",\"age\":1,\"tags\":[]}")));
        Assert.IsType<JsonLiteException>(Record.Exception(() => JsonLiteValue.Parse("[\"\\uDC00\"]")));
    }

    private static void Each<TLite, TRef>(TRef sample, List<string> failures, bool strictText = false)
    {
        var json = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(sample, Mirror.StjDefault));
        foreach (var (start, end) in Strings(json))
            foreach (var breaker in Breakers)
            {
                var middle = start + (end - start) / 2;
                Mirror.Compare<TLite, TRef>(Splice(json, middle, middle, breaker), Describe(json, start, breaker), failures, strictText);
                Mirror.Compare<TLite, TRef>(Splice(json, start, end, breaker), Describe(json, start, breaker), failures, strictText);
            }
    }

    // The content span (between the quotes) of every string token and property name in the input.
    private static IEnumerable<(int Start, int End)> Strings(byte[] json)
    {
        var spans = new List<(int, int)>();
        var reader = new Utf8JsonReader(json);
        while (reader.Read())
            if (reader.TokenType is JsonTokenType.String or JsonTokenType.PropertyName)
            {
                var start = (int)reader.TokenStartIndex + 1;
                spans.Add((start, start + reader.ValueSpan.Length));
            }
        return spans;
    }

    private static byte[] Splice(byte[] json, int from, int to, byte[] insert) =>
        json[..from].Concat(insert).Concat(json[to..]).ToArray();

    private static string Describe(byte[] json, int at, byte[] breaker) =>
        $"@{at} {BitConverter.ToString(breaker)} in {Encoding.UTF8.GetString(json)}";
}
