[← Documentation](README.md)

# Emitter API (contract version 5)

`Neemle.JsonLite.Emit` is the part of json.lite that turns Roslyn type symbols into a reader and a writer per type. The
standalone generator (`Neemle.JsonLite.Generator`) is one caller of it; another source generator can be a second caller
and emit the codecs for its own roots, so one assembly is served by exactly one emitter.

This page is the contract. Anything not named here (the private method names inside the emitted class, the order of
members in it, the local variable names) may change in any version. A change to anything named here bumps
`JsonLiteEmitter.ContractVersion`.

## Where the assembly is

The `Neemle.JsonLite` package carries `analyzers/dotnet/cs/Neemle.JsonLite.Emit.dll` next to the standalone generator.

- **Compile against it.** Reference the package with `GeneratePathProperty="true"` and add
  `<Reference Include="$(PkgNeemle_JsonLite)/analyzers/dotnet/cs/Neemle.JsonLite.Emit.dll" Private="false" />` to the
  embedding generator's project.
- **Load it at consumption.** The embedding package declares a dependency on `Neemle.JsonLite` that keeps its analyzers
  (no `exclude="Analyzers"` on the dependency). The compiler then loads `Neemle.JsonLite.Emit.dll` from the same analyzer
  directory as the standalone generator, and the embedding generator binds to it there.
- **Stand the standalone generator down.** The embedding package's `.props` sets `JsonLiteEmbedded=true`. With it, the
  standalone generator emits nothing, so the codecs of an assembly are registered once.
- **Pin the same Composer.** The emitter returns `Neemle.CSharpComposer` nodes. The embedding generator must be built
  against the same Composer version as the emitter (0.8.0 for contract version 5, 0.7.1 for contract version 4, 0.6.0 for
  contract versions 1 to 3). Both packages declare it as a dependency, so a consumer restores one copy. Since Composer
  0.7.0 every render formats the document (four-space indentation, lists and chains broken at 120 columns), so the
  emitted text is laid out by Composer; its tokens are the same as with 0.6.0.

## Entry points (`namespace Neemle.JsonLite.Emit`)

```csharp
public static class JsonLiteEmitter
{
    public const int ContractVersion = 5;
    public const string DefaultClassName = "JsonLiteCodecs";

    // Walks the roots and every data member reachable from them. Never throws for an unsupported shape: it reports a
    // diagnostic and leaves that member out.
    public static JsonLitePlan Plan(Compilation compilation, IEnumerable<ITypeSymbol> roots,
        JsonLiteEmitOptions options, CancellationToken cancellationToken = default);

    // One static class holding a [ModuleInitializer] that registers every codec of the plan, plus the private reader
    // and writer methods. Place it in a file or a namespace of your own, in a nullable-disabled context.
    public static CsTypeDeclaration BuildCodecClass(JsonLitePlan plan, string className = DefaultClassName);

    // A whole file: header, #nullable disable (the emitted code is nullable-oblivious), the namespace and the codec class.
    public static CsDocument BuildDocument(JsonLitePlan plan, string @namespace, string className = DefaultClassName);

    // BuildDocument(...).Render().
    public static string Render(JsonLitePlan plan, string @namespace, string className = DefaultClassName);

    // "Neemle.JsonLite.Generated.<token>", where the token is derived from the assembly name, so two assemblies never
    // emit the same full class name.
    public static string DefaultNamespace(Compilation compilation);
}

public static class JsonLiteRoots
{
    public const string RootAttributeName = "Neemle.JsonLite.JsonLiteRootAttribute";

    // The types named by [assembly: JsonLiteRoot(typeof(T))], each type declared in this compilation carrying
    // [JsonLiteRoot] (or the type its argument names), plus, for each attribute metadata name given:
    // a type declared in this compilation carrying it, and the declared type of a property, field or parameter carrying
    // it. Sorted and distinct.
    public static ImmutableArray<ITypeSymbol> Collect(Compilation compilation, IEnumerable<string> rootAttributeNames,
        CancellationToken cancellationToken = default);
}

public sealed class JsonLitePlan : IEquatable<JsonLitePlan>
{
    public ImmutableArray<Diagnostic> Diagnostics { get; }
    public ImmutableArray<string> RegisteredTypes { get; }   // fully qualified, sorted (ordinal)
    public bool IsEmpty { get; }                             // nothing to register
    // Value equality over the emitted model and the diagnostics, so an incremental pipeline can cache on it.
}

public sealed class JsonLiteEmitOptions
{
    public static JsonLiteEmitOptions Default { get; }

    public JsonLiteNaming Naming { get; init; }                         // CamelCase
    public JsonLiteEnumStyle EnumStyle { get; init; }                   // Number
    public ImmutableArray<string> NameAttributes { get; init; }         // [Neemle.JsonLite.JsonLiteNameAttribute, System.Text.Json.Serialization.JsonPropertyNameAttribute]
    public ImmutableArray<string> IgnoreAttributes { get; init; }       // [Neemle.JsonLite.JsonLiteIgnoreAttribute, System.Text.Json.Serialization.JsonIgnoreAttribute]
    public ImmutableArray<string> StringEnumAttributes { get; init; }   // [Neemle.JsonLite.JsonLiteStringEnumAttribute]
    public ImmutableArray<string> EnumMemberNameAttributes { get; init; } // [Neemle.JsonLite.JsonLiteNameAttribute, System.Text.Json.Serialization.JsonStringEnumMemberNameAttribute]
    public bool HonorJsonConverterAttribute { get; init; }              // true
    public ImmutableDictionary<string, JsonLiteAdapter> Adapters { get; init; } // empty; key = metadata name, e.g. "Ns.Box`1"

    public static JsonLiteEmitOptions FromBuildProperties(AnalyzerConfigOptions globalOptions);
}

public enum JsonLiteNaming { CamelCase, AsDeclared }
public enum JsonLiteEnumStyle { Number, String }

public sealed record JsonLiteAdapter(string WriteMethod, string ReadMethod);

public static class JsonLiteDiagnostics
{
    public static ImmutableArray<DiagnosticDescriptor> All { get; }
    // JSONLITE001 .. JSONLITE009, see diagnostics.md
}
```

### Option semantics

- **Precedence.** The order of `NameAttributes`, `IgnoreAttributes` and `EnumMemberNameAttributes` is their precedence: on
  one member the attribute present whose name comes first is used. An embedding generator that adds its own appends it, so
  json.lite's and System.Text.Json's keep precedence over it; one that wants to win puts its name first.
- **NameAttributes.** The first constructor argument, a string, is the JSON name of the member. It is used as written;
  `Naming` does not apply to it.
- **IgnoreAttributes.** No argument, or a `Condition` of `Always` (a named argument, or the only constructor argument when
  it is an enum), removes the member. `WhenWritingNull` writes the
  member only when its value is not null; `WhenWritingDefault` writes it only when
  `EqualityComparer<T>.Default.Equals(value, default(T))` is false; both are still read. `Never` keeps it. Any other condition is JSONLITE004,
  and so is a `Condition` that is an array, a type, `null` or a value that does not resolve: the member is kept. An attribute without a `Condition`
  and with any other constructor argument (a `params` array) ignores the member always.
- **EnumMemberNameAttributes.** The first constructor argument of the attribute on an enum member, a string, is the member's name when
  the enum is written as a string; any other argument is not a name and the member keeps its own. Unlike `NameAttributes`,
  `IgnoreAttributes` and `StringEnumAttributes`, this list is set only through this API: there is no build property for it, so
  the standalone generator always uses the default pair.
- **Attribute arguments.** Every argument is read through one function, `AttributeArguments.TryRead`, that reads a primitive, an enum
  value or a type of the type asked for and reports anything else (an array, a value that did not resolve, a null) as not read;
  no attribute, however it is declared, makes the emitter throw.
- **StringEnumAttributes.** Marker attributes on an enum type, or on a member of an enum type, that make that enum use the
  string style whatever `EnumStyle` says.
- **HonorJsonConverterAttribute.** `[JsonConverter(typeof(JsonStringEnumConverter))]` or
  `[JsonConverter(typeof(JsonStringEnumConverter<T>))]` on an enum type or a member marks it as string-styled. Any other
  `[JsonConverter]` is JSONLITE004.
- **Adapters.** The emitter does not expand a type that has an adapter; it calls the adapter's two static methods instead.
  The methods are fully qualified (`global::Ns.Type.Method`).
  - A non-generic type `T`: `void W(Utf8JsonWriter writer, T value)` and
    `T R(ref Utf8JsonReader reader, JsonLiteReadOptions options)`.
  - A generic definition `G<T1..Tn>` (key `Ns.G`n`): `void W<T1..Tn>(Utf8JsonWriter writer, G<T1..Tn> value,
    JsonWriteHandler<T1> w1, ..)` and `G<T1..Tn> R<T1..Tn>(ref Utf8JsonReader reader, JsonLiteReadOptions options,
    JsonReadHandler<T1> r1, ..)`. The handlers read and write the type arguments with json.lite's own codecs.
  - The reader of an adapter is called only when the member is present in the input. An absent member keeps
    `default(T)`, so an adapter can tell absent, `null` and a value apart.

## Runtime contract the emitted code relies on (`Neemle.JsonLite.Runtime`, namespace `Neemle.JsonLite`)

```csharp
public delegate void JsonWriteHandler<in T>(Utf8JsonWriter writer, T value);
public delegate T JsonReadHandler<out T>(ref Utf8JsonReader reader, JsonLiteReadOptions options);

public static class JsonCodec<T>
{
    public static bool IsRegistered { get; }
    public static void Register(JsonWriteHandler<T> write, JsonReadHandler<T> read); // first registration wins
    public static void Write(Utf8JsonWriter writer, T value);
    public static T Read(ref Utf8JsonReader reader, JsonLiteReadOptions? options = null);
    public static string Serialize(T value);
    public static byte[] SerializeToUtf8Bytes(T value);
    public static T Deserialize(string json, JsonLiteReadOptions? options = null);
    public static T Deserialize(ReadOnlySpan<byte> utf8Json, JsonLiteReadOptions? options = null);
}

public static class JsonCodec
{
    public static string Write<T>(T value);           // JsonCodec<T>.Serialize
    public static T Read<T>(string json);              // JsonCodec<T>.Deserialize
}

public sealed class JsonLiteReadOptions
{
    public static JsonLiteReadOptions Default { get; }  // case-sensitive names, numbers only from number tokens
    public static JsonLiteReadOptions Web { get; }      // both relaxations on, as JsonSerializerDefaults.Web reads
    public bool PropertyNameCaseInsensitive { get; init; }
    public bool NumbersFromStrings { get; init; }
}

public class JsonLiteException : JsonException { }    // every refusal; malformed input surfaces as JsonException

public sealed class JsonLiteValue : IEquatable<JsonLiteValue> { … }   // JSON of any shape; see dynamic-values.md
public enum JsonLiteKind { Null, Bool, Number, String, Array, Object }
// Model attributes: JsonLiteName, JsonLiteIgnore (+ JsonLiteIgnoreCondition), JsonLiteStringEnum, JsonLiteRequired,
// JsonLiteConstructor, JsonLiteDisallowUnmapped; see supported-shapes.md.

[AttributeUsage(AttributeTargets.Assembly | AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Enum, AllowMultiple = true)]
public sealed class JsonLiteRootAttribute : Attribute { public JsonLiteRootAttribute(); public JsonLiteRootAttribute(Type type); public Type? Type { get; } }
```

### Reader and writer conventions

- A reader is entered with the reader positioned on the first token of the value and leaves it on the last token of the
  value (the same convention as a `JsonConverter<T>`). The reader must hold the whole value (`Skip` is used for unknown
  members).
- A writer writes exactly one JSON value.
- `JsonCodec<T>` throws `InvalidOperationException` naming `T` and the fix when no codec was registered for `T`. The codec
  of `JsonLiteValue` is built into the runtime and is registered in every assembly.
- A type whose metadata name is `Neemle.JsonLite.JsonLiteValue` is planned as a primitive: the emitted code calls
  `JsonLiteRead.Dynamic` and `JsonLiteWrite.Dynamic`, which read a JSON `null` as `JsonLiteValue.Null` and write a C# `null`
  as `null`.
- The reader helpers refuse a string or name whose text is not valid UTF-8 with a `JsonLiteException`, never an
  `InvalidOperationException`.
