<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="https://raw.githubusercontent.com/neemle/json.lite/main/src/PackageAssets/logo-dark.svg">
    <img src="https://raw.githubusercontent.com/neemle/json.lite/main/src/PackageAssets/logo.svg" alt="json.lite" width="480" height="120">
  </picture>
</p>

# Neemle.JsonLite

[![ci](https://github.com/neemle/json.lite/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/neemle/json.lite/actions/workflows/ci.yml)
[![NuGet](https://img.shields.io/nuget/vpre/Neemle.JsonLite?logo=nuget)](https://www.nuget.org/packages/Neemle.JsonLite)
[![NuGet downloads](https://img.shields.io/nuget/dt/Neemle.JsonLite?logo=nuget&label=downloads)](https://www.nuget.org/packages/Neemle.JsonLite)
[![Coverage](https://img.shields.io/badge/coverage-100%25-brightgreen)](https://github.com/neemle/json.lite/blob/main/docs/contributing/coverage-gate.md)
[![.NET](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet)](https://dotnet.microsoft.com/)
[![License: MIT](https://img.shields.io/github/license/neemle/json.lite)](https://github.com/neemle/json.lite/blob/main/LICENSE)
[![GitHub stars](https://img.shields.io/github/stars/neemle/json.lite?style=flat&logo=github)](https://github.com/neemle/json.lite/stargazers)
[![Last commit](https://img.shields.io/github/last-commit/neemle/json.lite)](https://github.com/neemle/json.lite/commits/main)
[![Buy me a coffee](https://img.shields.io/badge/Buy%20me%20a%20coffee-ratushnyi-FFDD00?logo=buymeacoffee&logoColor=black)](https://buymeacoffee.com/ratushnyi)

A source generator that writes a JSON reader and writer for each of your types at build time, for .NET 10.

- **No reflection.** The generated code calls `Utf8JsonReader` and `Utf8JsonWriter` directly: no
  `JsonSerializerContext`, nothing to register, NativeAOT-friendly.
- **Same bytes as System.Text.Json.** Output, and what is accepted and refused, match the System.Text.Json source
  generator for every supported shape; the tests check both against it.
- **No System.Text.Json in your model.** Its own attributes and a JSON value of any shape; the System.Text.Json
  attributes still work.
- **Never a guess.** A shape it cannot write faithfully is a build error, not a silent fallback.

## Install

```bash
dotnet add package Neemle.JsonLite --prerelease
```

## Serialize a model

```csharp
using Neemle.JsonLite;

[assembly: JsonLiteRoot(typeof(Order))]

public sealed record Order(Guid Id, IReadOnlyList<Line> Lines);
public sealed record Line(string Sku, int Quantity);

string json = JsonCodec<Order>.Serialize(order);   // {"id":"...","lines":[{"sku":"a","quantity":2}]}
Order back = JsonCodec<Order>.Deserialize(json);
```

Every type reachable from a root gets a codec too.

## JSON of any shape

```csharp
public sealed record Ticket(string Title)
{
    public Dictionary<string, JsonLiteValue>? Fields { get; init; }
}

var ticket = JsonCodec<Ticket>.Deserialize("""{"title":"t","fields":{"estimate":2.50}}""");
decimal estimate = ticket.Fields!["estimate"].GetDecimal();   // 2.5, and written back as 2.50
```

## Documentation

Full user documentation is in [docs](https://github.com/neemle/json.lite/tree/main/docs):

- [Quickstart](https://github.com/neemle/json.lite/blob/main/docs/quickstart.md)
- [Supported shapes and attributes](https://github.com/neemle/json.lite/blob/main/docs/supported-shapes.md)
- [Dynamic values](https://github.com/neemle/json.lite/blob/main/docs/dynamic-values.md)
- [Build properties](https://github.com/neemle/json.lite/blob/main/docs/build-properties.md)
- [Diagnostics](https://github.com/neemle/json.lite/blob/main/docs/diagnostics.md)
- [Embedding the emitter in your own generator](https://github.com/neemle/json.lite/blob/main/docs/emitter-api.md)
- [Changelog](https://github.com/neemle/json.lite/blob/main/docs/changelog.md)

## Contributing

Want to fix or improve something? See the [contributing guide](https://github.com/neemle/json.lite/blob/main/docs/contributing/README.md).

## Support

If json.lite saves you time, you can support its development:

[![Buy me a coffee](https://img.shields.io/badge/Buy%20me%20a%20coffee-ratushnyi-FFDD00?style=for-the-badge&logo=buymeacoffee&logoColor=black)](https://buymeacoffee.com/ratushnyi)

## License

MIT. See [LICENSE](https://github.com/neemle/json.lite/blob/main/LICENSE).
