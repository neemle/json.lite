using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Neemle.JsonLite.Tests.Fixtures;
using Xunit;

namespace Neemle.JsonLite.Tests;

public sealed class DifferentialTests
{
    private static readonly JsonSerializerOptions StjDefault = new()
    {
        TypeInfoResolver = ReferenceContext.Default,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private static readonly JsonSerializerOptions StjWeb = new(JsonSerializerDefaults.Web)
    {
        TypeInfoResolver = ReferenceContext.Default,
    };

    private static readonly string[] Alternates =
    {
        "null", "true", "false", "0", "-1", "1.5", "1e2", "300", "-129", "99999999999999999999", "\"x\"", "\"1\"", "\"\"",
        "{}", "[]", "[1]", "{\"a\":1}", "\"00000000-0000-0000-0000-000000000001\"", "\"2026-01-02T03:04:05Z\"",
        "\"2026-01-02T03:04:05+02:00\"", "\"2026-13-45\"", "\"Sad\"", "\"sad\"", "\"VERYHAPPY\"", "\"Nope\"", "\"Green\"",
        "\"5\"", "\"0x10\"", "\" 1\"", "\"ab\"", "\"\\u0041\"", "\"NaN\"",
        "\"2026-12-01\"", "\"2024-02-29\"", "\"2026-02-29\"", "\"0000-01-01\"", "\"10:20:30\"", "\"9:5\"", "\"23:59:59.9999999\"",
        "\"24:00:00\"", "\"1.02:03:04.5\"", "\"-00:00:01\"", "\"2026\\u002D12-01\"", "\"\\uD800\"", "\"a\\uDC00\"", "1.50", "-0", "1E+2",
    };

    [Fact]
    public void Writes_the_same_bytes_as_the_System_Text_Json_source_generator()
    {
        var failures = new List<string>();
        Write(Samples.Primitives(), failures);
        Write(Samples.Person(), failures);
        Write(Samples.WithRequired(), failures);
        Write(Samples.StrictPosition(), failures);
        Write(Samples.StrictSettable(), failures);
        Write(Samples.LooseSettable(), failures);
        Write(Samples.WriteOnly(), failures);
        Write(Samples.IgnoredSlot(), failures);
        Write(Samples.Derived(), failures);
        Write(Samples.OverrideReply(), failures);
        Write(Samples.Inner(), failures);
        Write(Samples.OuterBox(), failures);
        Write(Samples.Collections(), failures);
        Write(new Collections(), failures);
        Write(Samples.Renamed(), failures);
        Write(Samples.WithElement(), failures);
        Write(Samples.Defaults(), failures);
        Write(Samples.CtorDefaults(), failures);
        Write(Samples.Holder(), failures);
        Write(Samples.Tree(), failures);
        Write(Samples.GetOnly(), failures);
        Write(new List<Person> { Samples.Person() }, failures);
        Write(new Dictionary<string, Box<Person>> { ["a"] = new() { Content = Samples.Person() } }, failures);
        Write(new[] { 1, 2, 3 }, failures);
        Write(Guid.NewGuid(), failures);
        Write(Color.Green, failures);
        Write((Color)77, failures);
        Write(Mood.Sad, failures);
        Write((Mood)9, failures);
        Write(new Point(-1, 1), failures);
        Write("text", failures);
        Write<string>(null!, failures);
        Write<Person>(null!, failures);
        var optional = Samples.Renamed();
        optional.Optional = "present";
        Write(optional, failures);
        Write(new DefaultSkips(), failures);
        Write(Samples.DefaultSkipsSet(), failures);
        Write(new List<DefaultSkips> { new(), Samples.DefaultSkipsSet() }, failures);
        Write(Samples.Temporal(), failures);
        Write(new Temporal(), failures);
        Write(Samples.DatedTerm(), failures);
        Write(new List<Temporal> { Samples.Temporal(), new() }, failures);
        Write(new DateOnly(2026, 12, 1), failures);
        Write<TimeOnly?>(new TimeOnly(23, 59, 59, 999, 999), failures);
        Write<TimeOnly?>(null, failures);
        Write(TimeSpan.MinValue, failures);
        Write(TimeSpan.MaxValue, failures);
        Assert.True(failures.Count == 0, string.Join("\n", failures));
    }

    [Fact]
    public void Random_values_write_the_same_bytes_and_read_back_to_the_same_value()
    {
        var random = new Random(20261128);
        var failures = new List<string>();
        for (var i = 0; i < 500; i++)
        {
            var value = Samples.Primitives(random);
            Write(value, failures);
            var text = JsonCodec<Primitives>.Serialize(value);
            var again = JsonCodec<Primitives>.Serialize(JsonCodec<Primitives>.Deserialize(text));
            if (again != text) failures.Add($"round trip changed {text} into {again}");
        }
        Assert.True(failures.Count == 0, string.Join("\n", failures.Take(20)));
    }

    [Fact]
    public void A_constructor_parameter_bound_to_an_ignored_member_receives_its_default_like_System_Text_Json()
    {
        const string input = "{\"name\":\"w\",\"hidden\":[1,2],\"count\":5}";
        var stj = JsonSerializer.Deserialize<WriteOnly>(input, StjDefault)!;
        var lite = JsonCodec<WriteOnly>.Deserialize(input);
        Assert.Equal("w", stj.Name);
        Assert.Equal("w", lite.Name);
        Assert.Null(stj.Hidden);
        Assert.Null(lite.Hidden);
    }

    [Fact]
    public void A_WhenWritingDefault_member_is_left_out_at_its_default_and_written_otherwise_like_System_Text_Json()
    {
        Assert.Equal("{\"always\":\"\"}", JsonCodec<DefaultSkips>.Serialize(new DefaultSkips()));
        Assert.Equal(
            "{\"count\":-3,\"maybeCount\":0,\"text\":\"\",\"at\":{\"x\":0,\"y\":1},\"color\":5,\"tags\":[],\"always\":\"a\"}",
            JsonCodec<DefaultSkips>.Serialize(Samples.DefaultSkipsSet()));
        Assert.Equal(JsonSerializer.Serialize(new DefaultSkips(), StjDefault), JsonCodec<DefaultSkips>.Serialize(new DefaultSkips()));
        var read = JsonCodec<DefaultSkips>.Deserialize("{\"count\":0,\"text\":null}");
        Assert.Equal(0, read.Count);
        Assert.Null(read.Text);
    }

    private static int compared;

    [Fact]
    public void Accepts_and_refuses_the_same_inputs_as_the_System_Text_Json_source_generator()
    {
        var failures = new List<string>();
        Corpus(Samples.Primitives(), failures);
        Corpus(Samples.Person(), failures);
        Corpus(Samples.WithRequired(), failures);
        Corpus(Samples.StrictPosition(), failures);
        Corpus(Samples.StrictSettable(), failures);
        Corpus(Samples.LooseSettable(), failures);
        Corpus(Samples.WriteOnly(), failures);
        Corpus(Samples.Derived(), failures);
        Corpus(Samples.Inner(), failures);
        Corpus(Samples.OuterBox(), failures);
        Corpus(Samples.Collections(), failures);
        Corpus(Samples.Renamed(), failures);
        Corpus(Samples.WithElement(), failures);
        Corpus(Samples.Defaults(), failures);
        Corpus(Samples.CtorDefaults(), failures);
        Corpus(Samples.Holder(), failures);
        Corpus(Samples.Tree(), failures);
        Corpus(Samples.GetOnly(), failures);
        Corpus(Samples.DefaultSkipsSet(), failures);
        Corpus(Samples.Temporal(), failures);
        Corpus(Samples.DatedTerm(), failures);
        Corpus(new DateOnly(2026, 12, 1), failures);
        Corpus<TimeOnly?>(new TimeOnly(10, 20, 30), failures);
        Corpus(TimeSpan.FromHours(-26.5), failures);
        Corpus(new List<Person> { Samples.Person() }, failures);
        Corpus(new Dictionary<string, Box<Person>> { ["a"] = new() { Content = Samples.Person() } }, failures);
        Corpus(new[] { 1, 2, 3 }, failures);
        Corpus(Guid.Empty, failures);
        Corpus(Color.Green, failures);
        Corpus(Mood.Sad, failures);
        Corpus(new Point(1, 2), failures);
        Corpus("text", failures);
        Assert.True(compared > 10000, $"only {compared} comparisons ran; the corpus generator lost its mutations");
        Assert.True(failures.Count == 0, failures.Count + " differences:\n" + string.Join("\n", failures.Take(150)));
    }

    [Fact]
    public void Dates_times_and_durations_are_strings_in_the_forms_System_Text_Json_writes_and_read_back()
    {
        var text = JsonCodec<DatedTerm>.Serialize(Samples.DatedTerm());
        Assert.Equal("{\"effectiveFrom\":\"2026-12-01\",\"effectiveTo\":null,\"opensAt\":\"09:30:00\",\"grace\":\"01:30:00\"}", text);
        Assert.Equal(Samples.DatedTerm(), JsonCodec<DatedTerm>.Deserialize(text));
        Assert.Equal("\"23:59:59.9999990\"", JsonCodec<TimeOnly?>.Serialize(new TimeOnly(23, 59, 59, 999, 999)));
        Assert.Equal("\"-1.02:03:04.0050000\"", JsonCodec<TimeSpan>.Serialize(-new TimeSpan(1, 2, 3, 4, 5)));
        var read = JsonCodec<DatedTerm>.Deserialize(
            "{\"effectiveFrom\":\"2026\\u002D12-01\",\"effectiveTo\":\"2027-01-31\",\"opensAt\":\"9:5\",\"grace\":\"1.00:00:00\"}");
        Assert.Equal(new DatedTerm(new DateOnly(2026, 12, 1), new DateOnly(2027, 1, 31), new TimeOnly(9, 5), TimeSpan.FromDays(1)), read);
    }

    [Fact]
    public void Random_dates_times_and_durations_write_the_same_bytes_and_read_back_to_the_same_value()
    {
        var random = new Random(20261129);
        var failures = new List<string>();
        for (var i = 0; i < 500; i++)
        {
            var value = Samples.Temporal(random);
            Write(value, failures);
            var text = JsonCodec<Temporal>.Serialize(value);
            var again = JsonCodec<Temporal>.Serialize(JsonCodec<Temporal>.Deserialize(text));
            if (again != text) failures.Add($"round trip changed {text} into {again}");
            var stj = JsonSerializer.Serialize(JsonSerializer.Deserialize<Temporal>(text, StjDefault), StjDefault);
            if (stj != text) failures.Add($"System.Text.Json read {text} as {stj}");
        }
        Assert.True(failures.Count == 0, string.Join("\n", failures.Take(20)));
    }

    [Theory]
    [InlineData("{\"day\":\"2026-02-30\"}")]
    [InlineData("{\"day\":\"2026-13-01\"}")]
    [InlineData("{\"day\":\"0000-01-01\"}")]
    [InlineData("{\"day\":\"2026-12-1\"}")]
    [InlineData("{\"day\":\"26-12-01\"}")]
    [InlineData("{\"day\":\"2026/12/01\"}")]
    [InlineData("{\"day\":\"2026-12-01T00:00:00\"}")]
    [InlineData("{\"day\":\" 2026-12-01\"}")]
    [InlineData("{\"day\":\"2026-12-01 \"}")]
    [InlineData("{\"day\":\"\"}")]
    [InlineData("{\"day\":20261201}")]
    [InlineData("{\"day\":null}")]
    [InlineData("{\"day\":{\"year\":2026,\"month\":12,\"day\":1}}")]
    [InlineData("{\"maybeDay\":\"2026-12-32\"}")]
    [InlineData("{\"days\":[\"2026-12-01\",\"x\"]}")]
    [InlineData("{\"time\":\"24:00:00\"}")]
    [InlineData("{\"time\":\"10:60\"}")]
    [InlineData("{\"time\":\"1.02:00:00\"}")]
    [InlineData("{\"time\":\"-01:00:00\"}")]
    [InlineData("{\"time\":\" 10:00\"}")]
    [InlineData("{\"time\":\"10\"}")]
    [InlineData("{\"time\":\"10:20:30.\"}")]
    [InlineData("{\"time\":\"10:20:30.12345678\"}")]
    [InlineData("{\"time\":36000}")]
    [InlineData("{\"maybeTime\":\"noon\"}")]
    [InlineData("{\"span\":\" 00:00:01\"}")]
    [InlineData("{\"span\":\"00:00:60\"}")]
    [InlineData("{\"span\":\"\"}")]
    [InlineData("{\"span\":\"00:00:00:00\"}")]
    [InlineData("{\"span\":\"P1D\"}")]
    [InlineData("{\"span\":10}")]
    [InlineData("{\"maybeSpan\":\"00:00:01x\"}")]
    public void A_malformed_date_time_or_duration_is_refused_as_System_Text_Json_refuses_it_and_never_read_as_a_default(string input)
    {
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<Temporal>(input, StjDefault));
        Assert.IsType<JsonLiteException>(Record.Exception(() => JsonCodec<Temporal>.Deserialize(input)));
    }

    private static void Write<T>(T value, List<string> failures)
    {
        var expected = JsonSerializer.Serialize(value, StjDefault);
        var actual = JsonCodec<T>.Serialize(value);
        if (expected != actual) failures.Add($"{typeof(T).Name}: STJ wrote {expected} and json.lite wrote {actual}");
        var bytes = Encoding.UTF8.GetString(JsonCodec<T>.SerializeToUtf8Bytes(value));
        if (bytes != actual) failures.Add($"{typeof(T).Name}: the string and byte overloads disagree");
    }

    private static void Corpus<T>(T sample, List<string> failures)
    {
        var json = JsonSerializer.Serialize(sample, StjDefault);
        foreach (var input in Mutations(json).Distinct(StringComparer.Ordinal))
        {
            Compare<T>(input, json, StjDefault, JsonLiteReadOptions.Default, "default", failures);
            Compare<T>(input, json, StjWeb, JsonLiteReadOptions.Web, "web", failures);
        }
    }

    private static void Compare<T>(string input, string sample, JsonSerializerOptions stj, JsonLiteReadOptions lite, string mode, List<string> failures)
    {
        Interlocked.Increment(ref compared);
        var expected = Outcome(() => JsonSerializer.Deserialize<T>(input, stj), stj, out _);
        var actual = Outcome(() => JsonCodec<T>.Deserialize(input, lite), stj, out var unexpected);
        if (unexpected is not null)
            failures.Add($"{typeof(T).Name} [{mode}] {Excerpt(input, sample)}\n    json.lite threw {unexpected.GetType().Name}: {unexpected.Message}");
        else if (expected != actual)
            failures.Add($"{typeof(T).Name} [{mode}] {Excerpt(input, sample)}\n    STJ: {Cut(expected)}\n    json.lite: {Cut(actual)}");
    }

    private static string Cut(string text) => text.Length > 160 ? text[..160] + "..." : text;

    private static string Excerpt(string input, string sample)
    {
        var at = 0;
        while (at < input.Length && at < sample.Length && input[at] == sample[at]) at++;
        var start = Math.Max(0, at - 30);
        return "@" + at + ": ..." + input.Substring(start, Math.Min(input.Length - start, 110)) + "...";
    }

    private static string Outcome<T>(Func<T> read, JsonSerializerOptions printer, out Exception? unexpected)
    {
        unexpected = null;
        T value;
        try
        {
            value = read();
        }
        catch (JsonException)
        {
            return "refused";
        }
        catch (Exception e) when (e is InvalidOperationException or FormatException or NotSupportedException or ArgumentException)
        {
            unexpected = e;
            return "refused";
        }
        try
        {
            return "ok " + JsonSerializer.Serialize(value, printer);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or ArgumentException)
        {
            return "ok, unprintable: " + e.GetType().Name;
        }
    }

    internal static IEnumerable<string> Mutations(string json)
    {
        yield return json;
        yield return "";
        yield return "   ";
        yield return json + " x";
        yield return json + " " + json;
        yield return json.Length > 1 ? json[..^1] : "";
        yield return "/* c */" + json;
        yield return json + " // c";
        yield return "null";
        yield return " " + json + "\n";
        foreach (var alternate in Alternates) yield return alternate;
        var node = JsonNode.Parse(json);
        foreach (var mutated in Mutate(node, 0)) yield return mutated;
    }

    private static string? Replace(JsonNode container, object slot, string inner)
    {
        try
        {
            var copy = container.DeepClone();
            var value = JsonNode.Parse(inner, documentOptions: new JsonDocumentOptions { AllowTrailingCommas = true });
            if (copy is JsonObject o) o[(string)slot] = value;
            else ((JsonArray)copy)[(int)slot] = value;
            return copy.ToJsonString();
        }
        catch (Exception e) when (e is JsonException or ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }

    private static string? Replace(JsonArray array, string inner) => Replace(array, 0, inner);

    private static IEnumerable<string> Mutate(JsonNode? node, int depth)
    {
        if (node is JsonObject obj)
        {
            var text = obj.ToJsonString();
            yield return text.Length > 2 ? text[..^1] + ",}" : text;
            yield return text.Length > 2 ? text[..^1] + ",\"unknownMember\":{\"deep\":[1,2,{\"x\":null}]}}" : "{\"unknownMember\":1}";
            foreach (var name in obj.Select(p => p.Key).ToList())
            {
                var without = (JsonObject)obj.DeepClone();
                without.Remove(name);
                yield return without.ToJsonString();
                var renamed = text.Replace("\"" + name + "\":", "\"" + name.ToUpperInvariant() + "\":", StringComparison.Ordinal);
                yield return renamed;
                yield return text.Replace("\"" + name + "\":", "\"" + char.ToUpperInvariant(name[0]) + name[1..] + "\":", StringComparison.Ordinal);
                foreach (var alternate in Alternates)
                {
                    if (Replace(obj, name, alternate) is { } replaced) yield return replaced;
                    yield return text.Length > 2 ? text[..^1] + ",\"" + name + "\":" + alternate + "}" : text;
                }
                if (depth < 2)
                    foreach (var inner in Mutate(obj[name], depth + 1))
                    {
                        if (Replace(obj, name, inner) is { } replaced) yield return replaced;
                    }
            }
        }
        else if (node is JsonArray array)
        {
            var text = array.ToJsonString();
            yield return text.Length > 2 ? text[..^1] + ",]" : text;
            if (array.Count > 0)
            {
                foreach (var alternate in Alternates)
                {
                    if (Replace(array, alternate) is { } replaced) yield return replaced;
                    yield return text[..^1] + "," + alternate + "]";
                }
                if (depth < 2)
                    foreach (var inner in Mutate(array[0], depth + 1))
                    {
                        if (Replace(array, inner) is { } replaced) yield return replaced;
                    }
            }
        }
    }
}
