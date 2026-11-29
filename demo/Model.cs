using System.Text.Json;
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

public sealed record NewNote(string Title, Priority Priority = Priority.Low)
{
    public IReadOnlyList<string> Tags { get; init; } = Array.Empty<string>();
    public JsonElement? Extra { get; init; }
    public DateOnly? Due { get; init; }
}

public sealed record Note(Guid Id, string Title, Priority Priority, IReadOnlyList<string> Tags, DateTimeOffset Created)
{
    public JsonElement? Extra { get; init; }
    public DateOnly? Due { get; init; }
}

[JsonLiteRoot]
public sealed record Problem(string Error);
