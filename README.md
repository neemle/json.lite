<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="src/PackageAssets/logo-dark.svg">
    <img src="src/PackageAssets/logo.svg" alt="json.lite" width="480" height="120">
  </picture>
</p>

# json.lite

[![ci](https://github.com/neemle/json.lite/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/neemle/json.lite/actions/workflows/ci.yml)
[![NuGet](https://img.shields.io/nuget/vpre/Neemle.JsonLite?logo=nuget)](https://www.nuget.org/packages/Neemle.JsonLite)
[![.NET](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet)](https://dotnet.microsoft.com/)

A source generator that writes a JSON reader and writer for each of your types at build time. The generated code calls
`Utf8JsonWriter` and `Utf8JsonReader` directly: no reflection, no `JsonSerializerContext`, nothing to register by hand.
It is NativeAOT-friendly and its output is the same in every build.

```csharp
[assembly: Neemle.JsonLite.JsonLiteRoot(typeof(Order))]

public sealed record Order(Guid Id, IReadOnlyList<Line> Lines)
{
    public Dictionary<string, JsonLiteValue>? Fields { get; init; }   // JSON of any shape, kept byte for byte
}
public sealed record Line(string Sku, int Quantity);

var json = JsonCodec<Order>.Serialize(order);          // {"id":"...","lines":[{"sku":"a","quantity":2}],"fields":null}
var back = JsonCodec<Order>.Deserialize(json);
```

- **One package**, `Neemle.JsonLite`: the generator, the emitter other generators can embed, and the small runtime.
- **Bytes match the System.Text.Json source generator** for the supported shapes, and so does what is accepted and
  what is refused. The test suite checks both against the BCL generator on a mutation corpus.
- **No System.Text.Json in your model.** json.lite has its own attributes and its own dynamic value type; the
  `System.Text.Json` attributes are still honoured.

## Install

```
dotnet add package Neemle.JsonLite
```

Add `--prerelease` for a preview version; the versions are listed on
[nuget.org](https://www.nuget.org/packages/Neemle.JsonLite).

The package carries the generator and the emitter as analyzers, the runtime as `lib/net10.0`, and `buildTransitive`
props that expose the build properties below. It needs .NET 10. Its one dependency, `Neemle.CSharpComposer`, is used at
build time only and is never copied into your output.

## Runtime (`Neemle.JsonLite`)

| Type | What it is |
|------|------------|
| `JsonCodec<T>` | `Serialize`, `SerializeToUtf8Bytes`, `Deserialize(string or UTF-8 bytes, options)`, and `Write(writer, value)` / `Read(ref reader, options)` for your own reader and writer. Filled for every root by a generated module initializer; first registration wins. |
| `JsonCodec` | `Write<T>(T) -> string` and `Read<T>(string) -> T`, the shape a binding property can name. |
| `JsonLiteReadOptions` | `Default` (case-sensitive names, numbers only from number tokens) and `Web` (both relaxed, as `JsonSerializerDefaults.Web` reads). |
| `JsonLiteException` | Every json.lite refusal; it derives from `JsonException`, which is what malformed input throws, so catch `JsonException`. |
| `JsonLiteValue`, `JsonLiteKind` | An immutable JSON value of any shape with typed accessors, value equality and a byte-equal round trip. See [dynamic values](docs/dynamic-values.md). |
| `JsonLiteRoot` | Names a root on the assembly or on a type. |
| `JsonLiteName`, `JsonLiteIgnore`, `JsonLiteStringEnum`, `JsonLiteRequired`, `JsonLiteConstructor`, `JsonLiteDisallowUnmapped` | Model attributes. See [supported shapes](docs/supported-shapes.md#attributes). |

## Generator

Roots are named with `[assembly: JsonLiteRoot(typeof(T))]`, `[JsonLiteRoot]` on a type (or `[JsonLiteRoot(typeof(T))]`
on any type), or any attribute named in `JsonLiteRootAttributes` on a type, property, field or parameter. Every type
reachable from a root through public properties gets a codec too. A shape json.lite cannot write faithfully is a build
error (JSONLITE001 to JSONLITE008), never a guess. See the [quickstart](docs/quickstart.md),
[supported shapes](docs/supported-shapes.md) and [diagnostics](docs/diagnostics.md).

## Emitter (`Neemle.JsonLite.Emit`)

Another source generator can embed the emitter and emit the codecs of its own roots, with its own adapters, so one
assembly is served by exactly one emitter (`JsonLiteEmbedded=true` stands the standalone generator down). The contract
is versioned (`JsonLiteEmitter.ContractVersion`, now 4): see [emitter API](docs/emitter-api.md).

## Build properties

| Property | Default | Effect |
|----------|---------|--------|
| `JsonLiteRootAttributes` | (none) | Attribute full names whose carriers (or whose members' types) are roots; matched by name, from any assembly. |
| `JsonLiteNaming` | `CamelCase` | `CamelCase` or `AsDeclared` for names without a name attribute. |
| `JsonLiteEnumStyle` | `Number` | `Number` or `String` for enums without a string-style attribute. |
| `JsonLiteNameAttributes`, `JsonLiteIgnoreAttributes`, `JsonLiteStringEnumAttributes` | json.lite's and System.Text.Json's | Further attributes to honour, after the defaults. |
| `JsonLiteEmbedded` | (unset) | `true` when another generator embeds the emitter. |

Details: [build properties](docs/build-properties.md).

## Repository

| Path | What it is |
|------|------------|
| `src/Runtime` | `JsonCodec<T>`, `JsonLiteValue`, the attributes, the read options, the refusal exception and the helpers the generated code calls. |
| `src/Emit` | The type walk and the reader/writer emitter, written through Neemle.CSharpComposer. |
| `src/Generator` | The standalone incremental generator. |
| `src/Core` | The pack project (package id `Neemle.JsonLite`) and its `buildTransitive` files. |
| `tests/Tests` | Differential tests against the System.Text.Json source generator (bytes, and accept/refuse on a mutation corpus), `JsonLiteValue` against `JsonElement`, round-trip property tests and generator tests. |
| `tests/AotSmoke` | A `PublishAot` console checked by CI. |
| `tests/PackConsumer` | The throwaway consumer `scripts/PackCheck.cs` builds against the packed package. |
| `demo` | A console and a minimal-API endpoint that consume the packed package; `--check` drives it over HTTP. |

A project is named by its folder: `src/Emit` builds `Neemle.JsonLite.Emit` (assembly, root namespace and, where it is
packed, package id), and a namespace follows its folder (IDE0130 is an error in the build). The exceptions set their
name themselves: `src/Core` packs as `Neemle.JsonLite`, `src/Runtime` keeps the root namespace `Neemle.JsonLite`, and
`tests/AotSmoke` stays the plain `AotSmoke` console.

## Build, test, pack

```
dotnet restore Neemle.JsonLite.slnx --locked-mode
dotnet build Neemle.JsonLite.slnx -c Release --no-restore -warnaserror -p:JsonLiteCoverage=true
dotnet test tests/Tests/Tests.csproj -c Release --no-build \
  --settings tests/coverage.runsettings --collect:"XPlat Code Coverage" --results-directory TestResults
dotnet run scripts/CoverageGate.cs -- TestResults Tests
dotnet pack src/Core/Core.csproj -c Release -o artifacts
dotnet run scripts/PackCheck.cs -- package artifacts
dotnet run --project demo -c Release -- --check
dotnet publish tests/AotSmoke/AotSmoke.csproj -c Release -o aot-out && aot-out/AotSmoke
```

Packing needs Docker: the package icon is rendered from `src/PackageAssets/icon.svg` by an MSBuild target
(`RenderPackageIcon` in `src/Packaging.props`) in a pinned Alpine image, so no PNG is kept in the repository.

`PackCheck` restores the packed package into a folder of its own (it sets `NUGET_PACKAGES` for the consumer), so a
shared NuGet cache that already holds the same version cannot stand in for the fresh pack.

The library projects and the tests restore from committed `packages.lock.json` files; after a package reference
changes, run `dotnet restore` (without `--locked-mode`) and commit the updated lock files. `JsonLiteCoverage=true` keeps
the real source paths so coverlet can map the coverage; the package build keeps them mapped to `/_/`. The coverage gate
requires 100% line, branch and method coverage of the runtime, the emitter and the generator, and lists every uncovered
line, branch and method when it fails.

## CI and release

`.github/workflows/ci.yml` runs on pushes and pull requests to `main`: build and test with the coverage gate, the
NativeAOT smoke, and the package with `PackCheck` and the demo.

The package version is never written in the source. `Directory.Build.props` holds a `0.0.0-dev` placeholder for local
builds, and CI passes the version with `-p:Version`: `0.0.0-ci.<run number>` on pushes and pull requests (never
published), and the release tag on a release. Publishing a GitHub release tagged `v<major>.<minor>.<patch>`, optionally
with a `-prerelease` suffix, on a commit contained in `main`, packs that version, runs the same jobs and then pushes the
exact package they checked to nuget.org through NuGet Trusted Publishing; no API key is stored in the repository.

## Versioning

0.x: names and generated shapes may change between minor versions; each change is in the [CHANGELOG](CHANGELOG.md).

## License

MIT, see [LICENSE](LICENSE).
