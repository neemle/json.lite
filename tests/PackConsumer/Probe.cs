using Neemle.JsonLite;

[assembly: JsonLiteRoot(typeof(Probe.Reading))]

namespace Probe;

[JsonLiteStringEnum]
public enum Unit { Celsius, [JsonLiteName("K")] Kelvin }

public sealed record Reading(string Sensor, double Value, Unit Unit, IReadOnlyList<int> Samples)
{
    public required DateTimeOffset At { get; init; }

    [JsonLiteName("extra")]
    public Dictionary<string, JsonLiteValue>? Fields { get; init; }

    [JsonLiteIgnore(JsonLiteIgnoreCondition.WhenWritingNull)]
    public string? Note { get; init; }
}

[AttributeUsage(AttributeTargets.Property)]
public sealed class StoredAsJsonAttribute : Attribute
{
}

public sealed record Calibration(double Offset, string By);

public sealed class Device
{
    [StoredAsJson]
    public Calibration? Calibration { get; set; }
}

public static class Program
{
    public static int Main()
    {
        var reading = new Reading("s-1", 21.5, Unit.Kelvin, new[] { 1, 2 })
        {
            At = DateTimeOffset.UnixEpoch,
            Fields = new() { ["price"] = JsonLiteValue.NumberFromText("1.50"), ["tags"] = JsonLiteValue.Array("a", null) },
        };
        var json = JsonCodec<Reading>.Serialize(reading);
        const string expected = "{\"sensor\":\"s-1\",\"value\":21.5,\"unit\":\"K\",\"samples\":[1,2],\"at\":\"1970-01-01T00:00:00+00:00\",\"extra\":{\"price\":1.50,\"tags\":[\"a\",null]}}";
        if (json != expected)
        {
            Console.Error.WriteLine("unexpected json: " + json);
            return 1;
        }
        var back = JsonCodec.Read<Reading>(json);
        var calibration = JsonCodec<Calibration>.Serialize(new Calibration(0.25, "lab"));
        var ok = back.Sensor == "s-1" && back.Samples.Count == 2 && back.Fields!["price"].GetDecimal() == 1.5m
            && JsonCodec<Reading>.Serialize(back) == json && calibration == "{\"offset\":0.25,\"by\":\"lab\"}"
            && JsonLiteValue.Parse("{\"a\":[1.0]}") == JsonLiteValue.Parse("{\"a\":[1]}");
        Console.WriteLine(ok ? "consumer ok" : "consumer FAILED");
        return ok ? 0 : 1;
    }
}
