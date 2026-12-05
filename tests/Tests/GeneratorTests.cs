using System.Collections.Immutable;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Neemle.JsonLite.Generator;
using Xunit;

namespace Neemle.JsonLite.Tests;

public sealed partial class GeneratorTests
{
    private static readonly ImmutableArray<MetadataReference> References = LoadReferences();

    [Theory]
    [InlineData("JSONLITE001", "public sealed class Root { public System.IDisposable? Service { get; set; } }")]
    [InlineData("JSONLITE001", "public sealed class Root { public object? Anything { get; set; } }")]
    [InlineData("JSONLITE001", "public abstract class Shape { } public sealed class Root { public Shape? S { get; set; } }")]
    [InlineData("JSONLITE001", "public sealed class Root { public System.Action? Callback { get; set; } }")]
    [InlineData("JSONLITE001", "public sealed class Root { public System.Collections.Generic.Dictionary<int, string>? Map { get; set; } }")]
    [InlineData("JSONLITE001", "public sealed class Root { public int[,]? Grid { get; set; } }")]
    [InlineData("JSONLITE001", "public sealed class Root { public (int, string) Pair { get; set; } }")]
    [InlineData("JSONLITE001", "public sealed class Root { public System.Collections.Generic.HashSet<int>? Set { get; set; } }")]
    [InlineData("JSONLITE001", "public sealed class Root { public byte[]? Payload { get; set; } }")]
    [InlineData("JSONLITE001", "public sealed class Root { public System.Half Ratio { get; set; } }")]
    [InlineData("JSONLITE001", "public sealed class Root { public System.Version? Version { get; set; } }")]
    [InlineData("JSONLITE001", "public sealed class Root { public System.Collections.Generic.KeyValuePair<string, int> Pair { get; set; } }")]
    [InlineData("JSONLITE002", "public sealed class Root { public Root.Secret? S { get; set; } private sealed class Secret { } }")]
    [InlineData("JSONLITE003", "public sealed class Root { public Root(int a) { } public Root(string b) { } public int A { get; set; } }")]
    [InlineData("JSONLITE003", "public sealed class Root { public Root(int missing) { } public int A { get; set; } }")]
    [InlineData("JSONLITE004", "public sealed class Root { [System.Text.Json.Serialization.JsonExtensionData] public System.Collections.Generic.Dictionary<string, System.Text.Json.JsonElement>? Extra { get; set; } }")]
    [InlineData("JSONLITE004", "public sealed class Root { [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWriting)] public int A { get; set; } }")]
    [InlineData("JSONLITE004", "public sealed class Conv : System.Text.Json.Serialization.JsonConverter<int> { public override int Read(ref System.Text.Json.Utf8JsonReader r, System.Type t, System.Text.Json.JsonSerializerOptions o) => 0; public override void Write(System.Text.Json.Utf8JsonWriter w, int v, System.Text.Json.JsonSerializerOptions o) { } } public sealed class Root { [System.Text.Json.Serialization.JsonConverter(typeof(Conv))] public int A { get; set; } }")]
    [InlineData("JSONLITE005", "[System.Flags] public enum F { A = 1, B = 2 } public sealed class Root { [System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<F>))] public F Value { get; set; } }")]
    [InlineData("JSONLITE006", "public sealed class Root { public int A { get; set; } [System.Text.Json.Serialization.JsonPropertyName(\"a\")] public int B { get; set; } }")]
    [InlineData("JSONLITE007", "public sealed class Box<T> { public T? Value { get; set; } } public sealed class Root { }", "Box<>")]
    public void Reports_an_unsupported_shape_instead_of_expanding_it(string id, string source, string root = "Root")
    {
        var run = Run($"[assembly: Neemle.JsonLite.JsonLiteRoot(typeof({root}))]\n" + source);
        Assert.Contains(run.Diagnostics, d => d.Id == id);
        Assert.All(run.Diagnostics, d => Assert.StartsWith("JSONLITE", d.Id));
    }

    [Fact]
    public void Generated_code_compiles_without_a_warning_under_nullable_and_warnings_as_errors()
    {
        var run = Run(SupportedSource);
        Assert.Empty(run.Diagnostics);
        var errors = run.Output.GetDiagnostics().Where(d => d.Severity >= DiagnosticSeverity.Warning).ToList();
        Assert.True(errors.Count == 0, string.Join("\n", errors) + "\n" + run.Text);
    }

    [Fact]
    public void Output_does_not_depend_on_PublishAot_and_is_deterministic()
    {
        var plain = Run(SupportedSource).Text;
        var aot = Run(SupportedSource, ("PublishAot", "true"), ("IsAotCompatible", "true")).Text;
        Assert.Equal(plain, aot);
        Assert.Equal(plain, Run(SupportedSource).Text);
        CodeText.Contains("ModuleInitializer", plain);
    }

    [Fact]
    public void Embedded_mode_stands_the_standalone_generator_down()
    {
        var run = Run(SupportedSource, ("JsonLiteEmbedded", "true"));
        Assert.Equal("", run.Text);
    }

    [Fact]
    public void A_configured_root_attribute_makes_the_member_type_a_root()
    {
        const string source = """
            namespace App;
            [System.AttributeUsage(System.AttributeTargets.All)] public sealed class StoredAsJsonAttribute : System.Attribute { }
            public sealed class Settings { public string Theme { get; set; } = ""; }
            public sealed class Entity { [StoredAsJson] public Settings? Settings { get; set; } }
            [StoredAsJson] public sealed record Marked(int A);
            """;
        var off = Run(source);
        Assert.Equal("", off.Text);
        var on = Run(source, ("JsonLiteRootAttributes", "App.StoredAsJsonAttribute"));
        CodeText.Contains("JsonCodec<global::App.Settings>.Register", on.Text);
        CodeText.Contains("JsonCodec<global::App.Marked>.Register", on.Text);
        CodeText.DoesNotContain("JsonCodec<global::App.Entity>", on.Text);
    }

    [Fact]
    public void A_root_attribute_from_an_assembly_json_lite_does_not_reference_is_matched_by_its_full_name()
    {
        var attributes = CSharpCompilation.Create("Storage.Attributes",
            new[] { CSharpSyntaxTree.ParseText("namespace Storage; [System.AttributeUsage(System.AttributeTargets.All)] public sealed class JsonColumnAttribute : System.Attribute { }") },
            References.Where(r => !Path.GetFileName(r.Display ?? "").StartsWith("Neemle.JsonLite", StringComparison.Ordinal)),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var image = new MemoryStream();
        Assert.True(attributes.Emit(image).Success);
        Assert.DoesNotContain(attributes.ReferencedAssemblyNames, a => a.Name.StartsWith("Neemle.JsonLite", StringComparison.Ordinal));
        const string source = """
            namespace App;
            public sealed class Settings { public string Theme { get; set; } = ""; public System.Collections.Generic.List<Nested.Item>? Items { get; set; } }
            public static class Nested { public sealed record Item(int Id, Neemle.JsonLite.JsonLiteValue? Extra); }
            public sealed class Entity
            {
                [Storage.JsonColumn] public Settings? Settings { get; set; }
                [Storage.JsonColumn] public System.Collections.Generic.Dictionary<string, Neemle.JsonLite.JsonLiteValue>? Fields { get; set; }
                [Storage.JsonColumn] public Neemle.JsonLite.JsonLiteValue? Raw;
                public int NotARoot { get; set; }
            }
            public sealed record Row(int Id, [Storage.JsonColumn] System.Collections.Generic.List<Nested.Item> Items);
            """;
        var run = Run(source, "Fixture.Assembly", MetadataReference.CreateFromImage(image.ToArray()), ("JsonLiteRootAttributes", " Other.Missing ; Storage.JsonColumnAttribute "));
        Assert.Empty(run.Diagnostics);
        CodeText.Contains("JsonCodec<global::App.Settings>.Register", run.Text);
        CodeText.Contains("JsonCodec<global::App.Nested.Item>.Register", run.Text);
        CodeText.Contains("JsonCodec<global::System.Collections.Generic.Dictionary<string, global::Neemle.JsonLite.JsonLiteValue>>.Register", run.Text);
        CodeText.Contains("JsonCodec<global::System.Collections.Generic.List<global::App.Nested.Item>>.Register", run.Text);
        CodeText.Contains("JsonCodec<global::Neemle.JsonLite.JsonLiteValue>.Register", run.Text);
        CodeText.Contains("global::Neemle.JsonLite.JsonLiteRead.Dynamic(ref r, o)", run.Text);
        CodeText.DoesNotContain("JsonCodec<global::App.Entity>", run.Text);
        CodeText.DoesNotContain("JsonCodec<global::App.Row>", run.Text);
        var problems = run.Output.GetDiagnostics().Where(d => d.Severity >= DiagnosticSeverity.Warning).ToList();
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    [Fact]
    public void Json_lite_attributes_come_before_System_Text_Json_attributes_and_a_build_property_attribute_after_both()
    {
        const string source = """
            [assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.Root))]
            namespace App;
            [System.AttributeUsage(System.AttributeTargets.All)] public sealed class WireNameAttribute(string name) : System.Attribute { public string Name { get; } = name; }
            public sealed class Root
            {
                [WireName("wire")] [System.Text.Json.Serialization.JsonPropertyName("stj")] [Neemle.JsonLite.JsonLiteName("lite")] public int A { get; set; }
                [WireName("wire")] [System.Text.Json.Serialization.JsonPropertyName("stj")] public int B { get; set; }
                [WireName("wire2")] public int C { get; set; }
                [System.Text.Json.Serialization.JsonIgnore] [Neemle.JsonLite.JsonLiteIgnore(Neemle.JsonLite.JsonLiteIgnoreCondition.WhenWritingDefault)] public int D { get; set; }
                [Neemle.JsonLite.JsonLiteIgnore] public int E { get; set; }
            }
            """;
        var run = Run(source, ("JsonLiteNameAttributes", "App.WireNameAttribute"));
        Assert.Empty(run.Diagnostics);
        CodeText.Contains("WritePropertyName(\"lite\")", run.Text);
        CodeText.Contains("WritePropertyName(\"stj\")", run.Text);
        CodeText.Contains("WritePropertyName(\"wire2\")", run.Text);
        CodeText.Contains("EqualityComparer<int>.Default.Equals(v.D, default(int))", run.Text);
        CodeText.DoesNotContain("WritePropertyName(\"wire\")", run.Text);
        CodeText.DoesNotContain("WritePropertyName(\"e\")", run.Text);
    }

    [Fact]
    public void A_root_attribute_on_a_type_names_that_type_or_the_type_it_is_given()
    {
        const string source = """
            namespace App;
            [Neemle.JsonLite.JsonLiteRoot] public sealed record Receipt(string Id);
            [Neemle.JsonLite.JsonLiteRoot(typeof(System.Collections.Generic.List<Line>))] public static class Boundary { }
            public sealed record Line(int Qty);
            public sealed record Unmarked(int A);
            [Neemle.JsonLite.JsonLiteRoot] public enum State { On, Off }
            """;
        var run = Run(source);
        Assert.Empty(run.Diagnostics);
        CodeText.Contains("JsonCodec<global::App.Receipt>.Register", run.Text);
        CodeText.Contains("JsonCodec<global::System.Collections.Generic.List<global::App.Line>>.Register", run.Text);
        CodeText.Contains("JsonCodec<global::App.State>.Register", run.Text);
        CodeText.DoesNotContain("JsonCodec<global::App.Boundary>", run.Text);
        CodeText.DoesNotContain("JsonCodec<global::App.Unmarked>", run.Text);
        Assert.Empty(run.Output.GetDiagnostics().Where(d => d.Severity >= DiagnosticSeverity.Warning));
    }

    [Fact]
    public void A_root_attribute_on_a_generic_type_definition_is_an_open_generic_root()
    {
        var run = Run("[Neemle.JsonLite.JsonLiteRoot] public sealed class Box<T> { public T? Value { get; set; } }");
        Assert.Contains(run.Diagnostics, d => d.Id == "JSONLITE007");
    }

    [Fact]
    public void The_walk_follows_data_members_only()
    {
        const string source = """
            [assembly: Neemle.JsonLite.JsonLiteRoot(typeof(Root))]
            public interface IClock { System.DateTime Now { get; } }
            public sealed class Clock : IClock { public System.DateTime Now => System.DateTime.UtcNow; public Service? Next { get; set; } }
            public sealed class Service { public IClock? Clock { get; set; } public int Value { get; set; } }
            public sealed class Root { public Service? Service { get; set; } }
            """;
        var run = Run(source);
        Assert.Contains(run.Diagnostics, d => d.Id == "JSONLITE001" && d.GetMessage().Contains("IClock"));
        CodeText.DoesNotContain("global::Clock", run.Text);
    }

    [Fact]
    public void Same_named_types_in_two_assemblies_get_codecs_that_do_not_collide()
    {
        const string source = """
            [assembly: Neemle.JsonLite.JsonLiteRoot(typeof(Shared.Item))]
            namespace Shared { public sealed class Item { public int A { get; set; } } }
            """;
        var first = Run("[assembly: System.Runtime.CompilerServices.InternalsVisibleTo(\"Second.Lib\")]\n" + source, "First.Lib");
        CodeText.Contains("namespace Neemle.JsonLite.Generated.First_Lib", first.Text);
        Assert.Empty(first.Output.GetDiagnostics().Where(d => d.Severity >= DiagnosticSeverity.Warning));
        var second = Run(source.Replace("Shared", "Other"), "Second.Lib", first.Output.ToMetadataReference());
        CodeText.Contains("namespace Neemle.JsonLite.Generated.Second_Lib", second.Text);
        var problems = second.Output.GetDiagnostics().Where(d => d.Severity >= DiagnosticSeverity.Warning).ToList();
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    [Fact]
    public void Generic_nested_types_get_distinct_deterministic_names()
    {
        const string source = """
            [assembly: Neemle.JsonLite.JsonLiteRoot(typeof(N.Root))]
            namespace N;
            public sealed class Outer<T> { public sealed class Inner { public T? Item { get; set; } } }
            public sealed class Bar { public int B { get; set; } }
            public sealed class Foo<T> { public T? F { get; set; } }
            public sealed class Root
            {
                public Outer<int>.Inner? A { get; set; }
                public Outer<string>.Inner? B { get; set; }
                public System.Collections.Generic.Dictionary<string, Foo<Bar>>? C { get; set; }
                public System.Collections.Generic.Dictionary<string, Foo<Foo<Bar>>>? D { get; set; }
            }
            """;
        var run = Run(source);
        Assert.Empty(run.Diagnostics);
        Assert.Empty(run.Output.GetDiagnostics().Where(d => d.Severity >= DiagnosticSeverity.Warning));
        Assert.NotEqual(Emit.Planner.Mangle("global::N.Outer<int>.Inner", false), Emit.Planner.Mangle("global::N.Outer<string>.Inner", false));
        Assert.Equal(Emit.Planner.Mangle("global::N.Outer<int>.Inner", false), Emit.Planner.Mangle("global::N.Outer<int>.Inner", false));
    }

    [Fact]
    public void An_unrecognised_build_property_value_is_reported()
    {
        var run = Run(SupportedSource, ("JsonLiteEnumStyle", "Words"));
        Assert.Contains(run.Diagnostics, d => d.Id == "JSONLITE008" && d.GetMessage().Contains("Words"));
    }

    [Fact]
    public void Enum_style_string_writes_names()
    {
        var run = Run(SupportedSource, ("JsonLiteEnumStyle", "String"));
        CodeText.Contains("WriteStringValue(\"Up\")", run.Text);
        CodeText.DoesNotContain("WriteStringValue(\"Up\")", Run(SupportedSource).Text);
    }

    private const string SupportedSource = """
        [assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.Line))]
        [assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.Pair))]
        [assembly: Neemle.JsonLite.JsonLiteRoot(typeof(System.Collections.Generic.List<App.Pair?>))]
        namespace App;
        public enum Direction { Up, Down }
        public sealed record Line(string Name, System.Collections.Generic.IReadOnlyList<int> Points, Direction Direction = Direction.Down)
        {
            public string? Note { get; init; }
            public required System.Guid Id { get; init; }
            public System.Collections.Generic.Dictionary<string, Line?>? Children { get; set; }
            public System.Text.Json.JsonElement Extra { get; set; }
            public System.DateTimeOffset? When { get; set; }
            public decimal[] Amounts { get; set; } = System.Array.Empty<decimal>();
            public int @class { get; set; }
            public Neemle.JsonLite.JsonLiteValue? Any { get; set; }
            [Neemle.JsonLite.JsonLiteName("custom")] public System.Collections.Generic.Dictionary<string, Neemle.JsonLite.JsonLiteValue>? Fields { get; set; }
            [Neemle.JsonLite.JsonLiteIgnore(Neemle.JsonLite.JsonLiteIgnoreCondition.WhenWritingNull)] public System.Collections.Generic.List<Neemle.JsonLite.JsonLiteValue?>? Terms { get; set; }
        }
        public struct Pair { public int A { get; set; } public string? B { get; set; } }
        """;

    private sealed record RunResult(ImmutableArray<Diagnostic> Diagnostics, string Text, Compilation Output, Exception? Exception = null);

    private static RunResult Run(string source, params (string Key, string Value)[] properties) =>
        Run(source, "Fixture.Assembly", properties);

    private static RunResult Run(string source, string assembly, params (string Key, string Value)[] properties) =>
        Run(source, assembly, null, properties);

    private static RunResult Run(string source, string assembly, MetadataReference? extra, params (string Key, string Value)[] properties)
    {
        var compilation = CSharpCompilation.Create(assembly,
            new[] { CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Preview)) },
            extra is null ? References : References.Add(extra),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        var driver = CSharpGeneratorDriver.Create(
            new[] { new JsonLiteGenerator().AsSourceGenerator() },
            parseOptions: new CSharpParseOptions(LanguageVersion.Preview),
            optionsProvider: new Options(properties.ToDictionary(p => "build_property." + p.Key, p => p.Value)));
        var ran = driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diagnostics);
        var text = output.SyntaxTrees.Skip(1).Select(t => t.ToString()).FirstOrDefault() ?? "";
        return new RunResult(diagnostics, text, output, ran.GetRunResult().Results.Select(r => r.Exception).FirstOrDefault(e => e is not null));
    }

    private static ImmutableArray<MetadataReference> LoadReferences()
    {
        var paths = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator);
        return paths.Select(p => (MetadataReference)MetadataReference.CreateFromFile(p))
            .Append(MetadataReference.CreateFromFile(typeof(JsonCodec<>).Assembly.Location))
            .ToImmutableArray();
    }

    private sealed class Options(Dictionary<string, string> values) : AnalyzerConfigOptionsProvider
    {
        public override AnalyzerConfigOptions GlobalOptions { get; } = new Values(values);

        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => new Values(new());

        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => new Values(new());

        private sealed class Values(Dictionary<string, string> values) : AnalyzerConfigOptions
        {
            public override bool TryGetValue(string key, out string value) => values.TryGetValue(key, out value!);
        }
    }
}
