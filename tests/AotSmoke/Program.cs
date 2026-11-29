using System.Text.Json;
using Neemle.JsonLite;

[assembly: JsonLiteRoot(typeof(AotSmoke.Order))]

namespace AotSmoke;

public enum Status
{
    Open,
    Shipped,
}

public sealed record Line(string Sku, int Quantity, decimal Price);

public sealed record Order(Guid Id, DateTimeOffset Placed, Status Status, IReadOnlyList<Line> Lines)
{
    public Dictionary<string, string>? Tags { get; init; }
    public JsonElement Extra { get; init; }
    public DateOnly Due { get; init; }
    public TimeOnly? Cutoff { get; init; }
    [JsonLiteName("custom")]
    public Dictionary<string, JsonLiteValue>? Fields { get; init; }
    [JsonLiteIgnore]
    public string? Internal { get; init; }
}

public static class Program
{
    public static int Main()
    {
        var order = new Order(Guid.Parse("11111111-2222-3333-4444-555555555555"), new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero),
            Status.Shipped, new[] { new Line("a-1", 2, 9.95m) })
        {
            Tags = new Dictionary<string, string> { ["gift"] = "yes" },
            Extra = JsonDocument.Parse("{\"k\":[true,null]}").RootElement.Clone(),
            Due = new DateOnly(2026, 12, 1),
            Cutoff = new TimeOnly(17, 30),
            Fields = new Dictionary<string, JsonLiteValue> { ["weight"] = JsonLiteValue.NumberFromText("2.50"), ["meta"] = JsonLiteValue.Parse("{\"a\":[true,null,\"x\"]}") },
            Internal = "never written",
        };
        var json = JsonCodec<Order>.Serialize(order);
        const string expected = "{\"id\":\"11111111-2222-3333-4444-555555555555\",\"placed\":\"2026-01-02T03:04:05+00:00\",\"status\":1,"
            + "\"lines\":[{\"sku\":\"a-1\",\"quantity\":2,\"price\":9.95}],\"tags\":{\"gift\":\"yes\"},\"extra\":{\"k\":[true,null]},\"due\":\"2026-12-01\",\"cutoff\":\"17:30:00\",\"custom\":{\"weight\":2.50,\"meta\":{\"a\":[true,null,\"x\"]}}}";
        if (json != expected)
        {
            Console.Error.WriteLine("unexpected json: " + json);
            return 1;
        }
        var back = JsonCodec<Order>.Deserialize(json);
        if (JsonCodec<Order>.Serialize(back) != json || back.Lines[0].Price != 9.95m || back.Due != new DateOnly(2026, 12, 1)
            || back.Fields!["weight"].GetDecimal() != 2.5m || back.Fields["meta"]["a"]![2].GetString() != "x")
        {
            Console.Error.WriteLine("round trip changed the value");
            return 1;
        }
        try
        {
            JsonCodec<Order>.Deserialize("{\"status\":\"Shipped\"}");
            Console.Error.WriteLine("a string for a number-style enum was accepted");
            return 1;
        }
        catch (JsonException)
        {
        }
        Console.WriteLine("aot smoke ok");
        return 0;
    }
}
