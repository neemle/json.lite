using Neemle.JsonLite;

[assembly: JsonLiteRoot(typeof(Probe.Reading))]

namespace Probe;

public enum Unit { Celsius, Kelvin }

public sealed record Reading(string Sensor, double Value, Unit Unit, IReadOnlyList<int> Samples)
{
    public required DateTimeOffset At { get; init; }
}

public static class Program
{
    public static int Main()
    {
        var reading = new Reading("s-1", 21.5, Unit.Kelvin, new[] { 1, 2 }) { At = DateTimeOffset.UnixEpoch };
        var json = JsonCodec<Reading>.Serialize(reading);
        const string expected = "{\"sensor\":\"s-1\",\"value\":21.5,\"unit\":1,\"samples\":[1,2],\"at\":\"1970-01-01T00:00:00+00:00\"}";
        if (json != expected)
        {
            Console.Error.WriteLine("unexpected json: " + json);
            return 1;
        }
        var back = JsonCodec.Read<Reading>(json);
        Console.WriteLine(back.Sensor == "s-1" && back.Samples.Count == 2 ? "consumer ok" : "consumer FAILED");
        return back.Sensor == "s-1" ? 0 : 1;
    }
}
