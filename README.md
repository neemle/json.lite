# json.lite

A source generator that writes a `System.Text.Json` reader and writer for each of your types at build time. The generated
code calls `Utf8JsonWriter` and `Utf8JsonReader` directly: no reflection, no `JsonSerializerContext`, nothing to
register by hand. It is NativeAOT-friendly and its output is the same in every build.

```csharp
[assembly: Neemle.JsonLite.JsonLiteRoot(typeof(Order))]

public sealed record Order(Guid Id, IReadOnlyList<Line> Lines);
public sealed record Line(string Sku, int Quantity);

var json = JsonCodec<Order>.Serialize(order);          // {"id":"...","lines":[{"sku":"a","quantity":2}]}
var back = JsonCodec<Order>.Deserialize(json);
```

- **One package**, `Neemle.JsonLite`: the generator, the emitter other generators can embed, and the small runtime.
- **Bytes match the System.Text.Json source generator** for the supported shapes, and so does what is accepted and
  what is refused. The test suite checks both against the BCL generator on a mutation corpus.
- **Pre-release (0.x)**: names and generated shapes may change between versions.

## Documentation

- [Quickstart](docs/quickstart.md)
- [Supported shapes](docs/supported-shapes.md)
- [Diagnostics](docs/diagnostics.md)
- [Build properties](docs/build-properties.md)
- [Emitter API](docs/emitter-api.md): embedding the emitter in another source generator.

## Repository

| Path | What it is |
|------|------------|
| `src/Neemle.JsonLite.Runtime` | `JsonCodec<T>`, the read options, the refusal exception and the helpers the generated code calls. |
| `src/Neemle.JsonLite.Emit` | The type walk and the reader/writer emitter, written through Neemle.CSharpComposer. |
| `src/Neemle.JsonLite.Generator` | The standalone incremental generator. |
| `src/Neemle.JsonLite` | The pack project and its `buildTransitive` files. |
| `tests/Neemle.JsonLite.Tests` | Differential tests against the System.Text.Json source generator, round-trip property tests and generator tests. |
| `tests/AotSmoke` | A `PublishAot` console checked by CI. |
| `tests/PackConsumer` | The throwaway consumer `scripts/PackCheck.cs` builds against the packed package. |
| `demo` | A console and a minimal-API endpoint that consume the packed package; `--check` drives it over HTTP. |

## Build, test, pack

```
dotnet build Neemle.JsonLite.slnx -c Release -warnaserror
dotnet test tests/Neemle.JsonLite.Tests/Neemle.JsonLite.Tests.csproj -c Release --no-build
dotnet pack src/Neemle.JsonLite/Neemle.JsonLite.csproj -c Release -o artifacts
dotnet run scripts/PackCheck.cs -- package artifacts
dotnet run --project demo -c Release -- --check
```

## License

MIT, see [LICENSE](LICENSE).
