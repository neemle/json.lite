using System.Collections.Concurrent;
using System.Text.Json;
using Neemle.JsonLite;
using JsonLiteDemo;

if (args.Contains("--console"))
    return RunConsole();

var builder = WebApplication.CreateSlimBuilder(args);
var check = args.Contains("--check");
if (check) builder.WebHost.UseUrls("http://127.0.0.1:0");
builder.Logging.SetMinimumLevel(LogLevel.Warning);
var app = builder.Build();
var notes = new ConcurrentDictionary<Guid, Note>();

app.MapPost("/notes", async (HttpRequest request) =>
{
    NewNote input;
    try
    {
        input = await Json.ReadAsync<NewNote>(request);
    }
    catch (JsonException e)
    {
        return Json.Result(new Problem("invalid JSON body: " + e.Message), StatusCodes.Status400BadRequest);
    }
    var note = new Note(Guid.NewGuid(), input.Title, input.Priority, input.Tags, DateTimeOffset.UtcNow) { Extra = input.Extra, Due = input.Due, Fields = input.Fields, Owner = "server" };
    notes[note.Id] = note;
    return Json.Result(note, StatusCodes.Status201Created);
});
app.MapGet("/notes/{id:guid}", (Guid id) => notes.TryGetValue(id, out var note)
    ? Json.Result(note)
    : Json.Result(new Problem("no such note"), StatusCodes.Status404NotFound));
app.MapGet("/notes", () => Json.Result(notes.Values.OrderBy(n => n.Created).ToList()));

if (!check)
{
    app.Run();
    return 0;
}

await app.StartAsync();
var address = app.Urls.First();
var ok = await DemoCheck.RunAsync(address);
await app.StopAsync();
Console.WriteLine(ok ? "demo ok" : "demo FAILED");
return ok ? 0 : 1;

static int RunConsole()
{
    var note = new Note(Guid.Empty, "console", Priority.High, new[] { "a" }, DateTimeOffset.UnixEpoch)
    {
        Fields = new() { ["estimate"] = JsonLiteValue.NumberFromText("2.50"), ["labels"] = JsonLiteValue.Array("ui", "bug") },
    };
    var json = JsonCodec<Note>.Serialize(note);
    System.Console.WriteLine(json);
    System.Console.WriteLine(JsonCodec<Note>.Serialize(JsonCodec<Note>.Deserialize(json)) == json ? "round trip ok" : "round trip FAILED");
    return 0;
}
