[← Contributing](README.md)

# Build and test

```mermaid
flowchart LR
    SDK10([.NET 10 SDK]) --> build[build] & test[test] & aot[NativeAOT smoke]
    Docker([Docker]) --> pack[pack]
    pack --> check[PackCheck] & demo[demo]
```

| Task | Command |
|---|---|
| Restore (as CI does) | `dotnet restore Neemle.JsonLite.slnx --locked-mode` |
| Build | `dotnet build Neemle.JsonLite.slnx -c Release -warnaserror` |
| Test | `dotnet test tests/Tests -c Release` |
| Coverage | see [Coverage gate](coverage-gate.md) |
| Pack | `dotnet pack src/Core -c Release -o artifacts` |
| Check the package | `dotnet run scripts/PackCheck.cs -- package artifacts` |
| Run the demo against the package | `dotnet run --project demo -c Release -- --check` |
| NativeAOT smoke | `dotnet publish tests/AotSmoke -c Release -o aot-out && aot-out/AotSmoke` |
| Render only the icon | `dotnet msbuild src/Core/Core.csproj -t:RenderPackageIcon` |

> [!WARNING]
> Pack before `PackCheck` and the demo: both use the package in `artifacts/`, not the projects.

## Repository layout

| Path | Builds | Holds |
|---|---|---|
| `src/Runtime` | `Neemle.JsonLite.Runtime.dll` | `JsonCodec<T>`, `JsonLiteValue`, the attributes, the read options and the helpers the generated code calls |
| `src/Emit` | `Neemle.JsonLite.Emit.dll` | The type walk and the reader/writer emitter, written through Neemle.CSharpComposer |
| `src/Generator` | `Neemle.JsonLite.Generator.dll` | The standalone incremental generator |
| `src/Core` | the `Neemle.JsonLite` package | Packs the three above and the `buildTransitive` files |
| `tests/Tests` | | Differential tests against the System.Text.Json source generator, `JsonLiteValue` against `JsonElement`, generator tests |
| `tests/AotSmoke` | `AotSmoke` | A `PublishAot` console |
| `tests/PackConsumer` | | The throwaway consumer `PackCheck` builds against the package |
| `demo` | `JsonLiteDemo` | A console and a minimal API that use the packed package; see [demo](../demo.md) |
| `scripts` | | `CoverageGate.cs` and `PackCheck.cs`, file-based apps outside the solution |

A project is named by its folder: `src/Emit` builds `Neemle.JsonLite.Emit` (assembly, root namespace and package id),
and a namespace follows its folder, which the build enforces (IDE0130 is an error).

## Good to know

- `src/Emit` reads an attribute argument only through `AttributeArguments.TryRead`: `BannedSymbols.txt` bans
  `TypedConstant.Value` and `.Values` (Microsoft.CodeAnalysis.BannedApiAnalyzers, rule RS0030, an error under `-warnaserror`)
  and the one `#pragma warning disable RS0030` is inside `TryRead`. Roslyn throws when an array argument is read as a
  value. The ban sees statically bound accesses only.
- Dependencies restore from committed `packages.lock.json` files. After changing a package reference, run
  `dotnet restore` without `--locked-mode` and commit the updated lock files.
- Pack renders `src/PackageAssets/icon.svg` to PNG in a pinned Alpine image (NuGet takes only PNG), so packing needs
  Docker. It renders again only when the SVG changes.
- `PackCheck` restores the package into a folder of its own, so a NuGet cache holding the same version cannot stand in
  for the fresh pack.
- A local build is version `0.0.0-dev`; see [Releasing](releasing.md).
