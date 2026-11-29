using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Neemle.JsonLite.Emit;
using Xunit;

namespace Neemle.JsonLite.Tests;

public sealed class EmitterContractTests
{
    private const string Source = """
        namespace Host;
        public readonly struct Maybe<T> { public Maybe(T value) { Value = value; Present = true; } public T Value { get; } public bool Present { get; } }
        public sealed class Money { public long Cents { get; init; } }
        public sealed class Order { public Maybe<string> Note { get; set; } public Money? Total { get; set; } public int Count { get; set; } [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] public Maybe<string> Memo { get; set; } }
        public static class Adapters
        {
            public static void WriteMaybe<T>(System.Text.Json.Utf8JsonWriter w, Maybe<T> v, Neemle.JsonLite.JsonWriteHandler<T> inner)
            { if (v.Present) inner(w, v.Value); else w.WriteNullValue(); }
            public static Maybe<T> ReadMaybe<T>(ref System.Text.Json.Utf8JsonReader r, Neemle.JsonLite.JsonLiteReadOptions o, Neemle.JsonLite.JsonReadHandler<T> inner)
                => new Maybe<T>(inner(ref r, o));
            public static void WriteMoney(System.Text.Json.Utf8JsonWriter w, Money v) => w.WriteStringValue(v.Cents + "c");
            public static Money ReadMoney(ref System.Text.Json.Utf8JsonReader r, Neemle.JsonLite.JsonLiteReadOptions o)
                => new Money { Cents = long.Parse(r.GetString()!.TrimEnd('c')) };
        }
        """;

    [Fact]
    public void An_embedding_generator_plans_with_its_own_roots_and_adapters_and_places_the_class_itself()
    {
        var compilation = CSharpCompilation.Create("Embedder.Host",
            new[] { CSharpSyntaxTree.ParseText(Source) }, References(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        var options = new JsonLiteEmitOptions
        {
            Adapters = ImmutableDictionary.CreateRange(StringComparer.Ordinal, new[]
            {
                KeyValuePair.Create("Host.Maybe`1", new JsonLiteAdapter("global::Host.Adapters.WriteMaybe", "global::Host.Adapters.ReadMaybe")),
                KeyValuePair.Create("Host.Money", new JsonLiteAdapter("global::Host.Adapters.WriteMoney", "global::Host.Adapters.ReadMoney")),
            }),
        };
        var plan = JsonLiteEmitter.Plan(compilation, new ITypeSymbol[] { compilation.GetTypeByMetadataName("Host.Order")! }, options);
        Assert.Empty(plan.Diagnostics);
        Assert.Contains("global::Host.Order", plan.RegisteredTypes);
        Assert.Equal(plan, JsonLiteEmitter.Plan(compilation, new ITypeSymbol[] { compilation.GetTypeByMetadataName("Host.Order")! }, options));
        var text = JsonLiteEmitter.Render(plan, "Embedder.Generated", "HostCodecs");
        CodeText.Contains("static class HostCodecs", text);
        CodeText.Contains("global::Host.Adapters.ReadMaybe<string>", text);
        CodeText.Contains("EqualityComparer<global::Host.Maybe<string>>.Default.Equals(v.Memo, default(global::Host.Maybe<string>))", text);
        var output = compilation.AddSyntaxTrees(CSharpSyntaxTree.ParseText(text));
        var problems = output.GetDiagnostics().Where(d => d.Severity >= DiagnosticSeverity.Warning).ToList();
        Assert.True(problems.Count == 0, string.Join("\n", problems) + "\n" + text);
        Assert.Equal(4, JsonLiteEmitter.ContractVersion);
        Assert.Equal("Neemle.JsonLite.Generated.Embedder_Host", JsonLiteEmitter.DefaultNamespace(compilation));
    }

    private static ImmutableArray<MetadataReference> References() =>
        ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Select(p => (MetadataReference)MetadataReference.CreateFromFile(p))
            .Append(MetadataReference.CreateFromFile(typeof(JsonCodec<>).Assembly.Location))
            .ToImmutableArray();
}
