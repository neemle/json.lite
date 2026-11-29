using Neemle.JsonLite;

[assembly: JsonLiteRoot(typeof(JsonLiteDemo.Note))]
[assembly: JsonLiteRoot(typeof(JsonLiteDemo.NewNote))]
[assembly: JsonLiteRoot(typeof(List<JsonLiteDemo.Note>))]

namespace JsonLiteDemo;

public enum Priority
{
    Low,
    High,
}

// Fields is whatever the client attaches to a note: any JSON per key, kept exactly as sent (1.50 stays 1.50).
public sealed record NewNote(string Title, Priority Priority = Priority.Low)
{
    public IReadOnlyList<string> Tags { get; init; } = Array.Empty<string>();
    public JsonLiteValue? Extra { get; init; }
    public DateOnly? Due { get; init; }
    public Dictionary<string, JsonLiteValue>? Fields { get; init; }
}

public sealed record Note(Guid Id, string Title, Priority Priority, IReadOnlyList<string> Tags, DateTimeOffset Created)
{
    public JsonLiteValue? Extra { get; init; }
    public DateOnly? Due { get; init; }
    public Dictionary<string, JsonLiteValue>? Fields { get; init; }

    [JsonLiteIgnore]
    public string? Owner { get; init; }
}

[JsonLiteRoot]
public sealed record Problem(string Error);
