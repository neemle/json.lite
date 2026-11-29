# Neemle.JsonLite

A source generator that writes a JSON reader and writer for each of your types at build time, for .NET 10.

- **No reflection.** The generated code calls `Utf8JsonReader` and `Utf8JsonWriter` directly: no
  `JsonSerializerContext`, nothing to register, NativeAOT-friendly.
- **Same bytes as System.Text.Json.** Output, and what is accepted and refused, match the System.Text.Json source
  generator for every supported shape.
- **No System.Text.Json in your model.** Its own attributes and a JSON value of any shape; the System.Text.Json
  attributes still work.
- **Never a guess.** A shape it cannot write faithfully is a build error.

## Install

```bash
dotnet add package Neemle.JsonLite --prerelease
```

## Example

```csharp
using Neemle.JsonLite;

[assembly: JsonLiteRoot(typeof(Order))]

public sealed record Order(Guid Id, IReadOnlyList<Line> Lines)
{
    public Dictionary<string, JsonLiteValue>? Fields { get; init; }   // JSON of any shape, written back byte for byte
}
public sealed record Line(string Sku, int Quantity);

string json = JsonCodec<Order>.Serialize(order);
Order back = JsonCodec<Order>.Deserialize(json);
```

## Documentation

The full documentation is in [docs](https://github.com/neemle/json.lite/tree/main/docs): the
[quickstart](https://github.com/neemle/json.lite/blob/main/docs/quickstart.md),
[supported shapes](https://github.com/neemle/json.lite/blob/main/docs/supported-shapes.md),
[build properties](https://github.com/neemle/json.lite/blob/main/docs/build-properties.md) and the
[changelog](https://github.com/neemle/json.lite/blob/main/docs/changelog.md).

Its one dependency, `Neemle.CSharpComposer`, is used at build time only and is never copied into your output.
