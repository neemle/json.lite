# Neemle.JsonLite

A source generator that writes a JSON reader and writer for each of your types at build time, with the small runtime the
generated code calls. No reflection and no serializer context at run time (NativeAOT-friendly). Bytes, and what is
accepted and refused, match the System.Text.Json source generator for the supported shapes.

```csharp
using Neemle.JsonLite;

[assembly: JsonLiteRoot(typeof(Order))]

public sealed record Order(Guid Id, IReadOnlyList<Line> Lines)
{
    [JsonLiteName("ref")] public string? Reference { get; init; }
    [JsonLiteIgnore(JsonLiteIgnoreCondition.WhenWritingNull)] public string? Note { get; init; }
    public Dictionary<string, JsonLiteValue>? Fields { get; init; }   // JSON of any shape, written back byte for byte
}

var json = JsonCodec<Order>.Serialize(order);
var back = JsonCodec<Order>.Deserialize(json, JsonLiteReadOptions.Web);
decimal estimate = back.Fields!["estimate"].GetDecimal();
```

- **Runtime**: `JsonCodec<T>` (string, UTF-8 bytes, or your own `Utf8JsonReader`/`Utf8JsonWriter`), `JsonLiteValue` for
  JSON of any shape, its own model attributes (`JsonLiteName`, `JsonLiteIgnore`, `JsonLiteStringEnum`,
  `JsonLiteRequired`, `JsonLiteConstructor`, `JsonLiteDisallowUnmapped`; the System.Text.Json ones are honoured too).
  Every refusal is a `JsonException`.
- **Generator**: roots by `[JsonLiteRoot]`, or by any attribute you name in `JsonLiteRootAttributes` (matched by full
  name, from any library). Unsupported shapes are build errors, never guesses.
- **Emitter**: another source generator can embed it (`Neemle.JsonLite.Emit`, versioned contract).
- **Build properties**: `JsonLiteRootAttributes`, `JsonLiteNaming`, `JsonLiteEnumStyle`, `JsonLiteNameAttributes`,
  `JsonLiteIgnoreAttributes`, `JsonLiteStringEnumAttributes`, `JsonLiteEmbedded`.
- One build-time dependency, declared with compile assets only and never copied into your output:
  `Neemle.CSharpComposer` (the generator writes C# through it).

Documentation, CHANGELOG and source: https://github.com/neemle/json.lite
