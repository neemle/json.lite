using System.Text;
using System.Text.Json;
using Xunit;

namespace Neemle.JsonLite.Tests;

// Compares json.lite reading a type against System.Text.Json reading the type it mirrors: the same input either refused
// by both, or accepted by both and written back as the same text.
internal static class Mirror
{
    public static readonly JsonSerializerOptions StjDefault = new()
    {
        TypeInfoResolver = Fixtures.ReferenceContext.Default,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static readonly JsonSerializerOptions StjWeb = new(JsonSerializerDefaults.Web)
    {
        TypeInfoResolver = Fixtures.ReferenceContext.Default,
    };

    public const string Refused = "refused";
    public const string Unprintable = "ok, unprintable";

    // With strictText, System.Text.Json accepting text it cannot carry faithfully into a JsonElement counts as the refusal
    // json.lite gives at read time: a lone surrogate escape, which it fails to write back, and invalid UTF-8, which it
    // writes back as U+FFFD.
    public static void Compare<TLite, TRef>(byte[] input, string label, List<string> failures, bool strictText = false)
    {
        Compare<TLite, TRef>(input, StjDefault, JsonLiteReadOptions.Default, "default", label, failures, strictText);
        Compare<TLite, TRef>(input, StjWeb, JsonLiteReadOptions.Web, "web", label, failures, strictText);
    }

    public static int Compared;

    private static void Compare<TLite, TRef>(byte[] input, JsonSerializerOptions stj, JsonLiteReadOptions lite, string mode,
        string label, List<string> failures, bool strictText)
    {
        Interlocked.Increment(ref Compared);
        var expected = Outcome(() => JsonSerializer.Deserialize<TRef>(input, stj), v => JsonSerializer.Serialize(v, stj), out _);
        var actual = Outcome(() => JsonCodec<TLite>.Deserialize(input, lite), JsonCodec<TLite>.Serialize, out var unexpected);
        if (actual == Unprintable && expected == Unprintable) unexpected = null;
        if (strictText && (expected == Unprintable || actual == Refused && !System.Text.Unicode.Utf8.IsValid(input))) expected = Refused;
        if (unexpected is not null)
            failures.Add($"{typeof(TLite).Name} [{mode}] {label}\n    json.lite threw {unexpected.GetType().Name}: {unexpected.Message}");
        else if (expected != actual)
            failures.Add($"{typeof(TLite).Name} [{mode}] {label}\n    STJ: {Cut(expected)}\n    json.lite: {Cut(actual)}");
    }

    public static string Outcome<T>(Func<T> read, Func<T, string> write, out Exception? unexpected)
    {
        unexpected = null;
        T value;
        try
        {
            value = read();
        }
        catch (JsonException)
        {
            return Refused;
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException or FormatException or NotSupportedException)
        {
            unexpected = e;
            return Refused;
        }
        try
        {
            return "ok " + write(value);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or ArgumentException)
        {
            unexpected = e;
            return Unprintable;
        }
    }

    public static void AssertNone(List<string> failures) =>
        Assert.True(failures.Count == 0, failures.Count + " differences:\n" + string.Join("\n", failures.Take(60)));

    public static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text);

    private static string Cut(string text) => text.Length > 200 ? text[..200] + "..." : text;
}
