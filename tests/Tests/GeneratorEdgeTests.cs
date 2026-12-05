using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Neemle.JsonLite.Emit;
using Xunit;

namespace Neemle.JsonLite.Tests;

// The planner and the code writer run in the test process here, so their coverage counts: the build runs the
// generator over the fixtures in the compiler, where no coverage is collected.
public sealed partial class GeneratorTests
{
    [Fact]
    public void The_generator_run_in_process_over_the_test_sources_emits_what_the_build_emitted()
    {
        var project = ProjectDirectory();
        var built = Path.Combine(project, "obj", "gen", "Neemle.JsonLite.Generator", "Neemle.JsonLite.Generator.JsonLiteGenerator",
            "JsonLite.Codecs.g.cs");
        // Every source of the test project (fixtures live in Fixtures/), without the build output under bin/ and obj/.
        var sources = Directory.GetFiles(project, "*.cs", SearchOption.AllDirectories)
            .Where(path => Path.GetRelativePath(project, path).Split(Path.DirectorySeparatorChar)[0] is not ("bin" or "obj"))
            .Order(StringComparer.Ordinal)
            .Select(path => File.ReadAllText(path))
            .Append("global using System; global using System.Collections.Generic; global using System.IO; global using System.Linq; "
                + "global using System.Net.Http; global using System.Threading; global using System.Threading.Tasks;");
        var compilation = CSharpCompilation.Create("Neemle.JsonLite.Tests",
            sources.Select(s => CSharpSyntaxTree.ParseText(s, new CSharpParseOptions(LanguageVersion.Preview))),
            References,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        var driver = CSharpGeneratorDriver.Create(
            new[] { new Generator.JsonLiteGenerator().AsSourceGenerator() },
            parseOptions: new CSharpParseOptions(LanguageVersion.Preview),
            optionsProvider: new Options(new Dictionary<string, string>
            {
                ["build_property.JsonLiteRootAttributes"] = "Neemle.JsonLite.Tests.Fixtures.StoredAsJsonAttribute",
            }));
        driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diagnostics);
        Assert.Empty(diagnostics);
        var text = output.SyntaxTrees.Last().ToString();
        Assert.Equal(File.ReadAllText(built).Replace("\r\n", "\n"), text.Replace("\r\n", "\n"));
    }

    [Fact]
    public void Every_primitive_and_every_enum_underlying_type_gets_a_codec_that_compiles()
    {
        const string source = """
            [assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.All))]
            namespace App;
            public enum E8 : byte { A = 1 }
            public enum ES8 : sbyte { A = -1 }
            public enum E16 : short { A = 1 }
            public enum EU16 : ushort { A = 1 }
            public enum E32 { A = 1 }
            public enum EU32 : uint { A = 1 }
            public enum E64 : long { A = 1 }
            public enum EU64 : ulong { A = 1 }
            public enum Nothing { }
            public sealed class All
            {
                public string S { get; set; } = "";
                public bool Bo { get; set; }
                public char C { get; set; }
                public byte U8 { get; set; }
                public sbyte I8 { get; set; }
                public short I16 { get; set; }
                public ushort U16 { get; set; }
                public int I32 { get; set; }
                public uint U32 { get; set; }
                public long I64 { get; set; }
                public ulong U64 { get; set; }
                public float F { get; set; }
                public double D { get; set; }
                public decimal M { get; set; }
                public System.DateTime Dt { get; set; }
                public System.Guid G { get; set; }
                public System.DateTimeOffset Dto { get; set; }
                public System.DateOnly Day { get; set; }
                public System.TimeOnly Time { get; set; }
                public System.TimeSpan Span { get; set; }
                public System.Text.Json.JsonElement Element { get; set; }
                public Neemle.JsonLite.JsonLiteValue? Value { get; set; }
                public E8 A1 { get; set; }
                public ES8 A2 { get; set; }
                public E16 A3 { get; set; }
                public EU16 A4 { get; set; }
                public E32 A5 { get; set; }
                public EU32 A6 { get; set; }
                public E64 A7 { get; set; }
                public EU64 A8 { get; set; }
                [Neemle.JsonLite.JsonLiteStringEnum] public E8 S1 { get; set; }
                [Neemle.JsonLite.JsonLiteStringEnum] public EU64 S8 { get; set; }
                [Neemle.JsonLite.JsonLiteStringEnum] public Nothing Empty { get; set; }
                [Neemle.JsonLite.JsonLiteStringEnum] public E16? Maybe { get; set; }
            }
            """;
        var run = Run(source);
        Assert.Empty(run.Diagnostics);
        var problems = run.Output.GetDiagnostics().Where(d => d.Severity >= DiagnosticSeverity.Warning).ToList();
        Assert.True(problems.Count == 0, string.Join("\n", problems) + "\n" + run.Text);
        foreach (var reader in new[] { "Byte", "SByte", "Int16", "UInt16", "Int32", "UInt32", "Int64", "UInt64", "Single", "Double",
                     "Decimal", "Char", "Boolean", "Guid", "DateTime", "DateTimeOffset", "DateOnly", "TimeOnly", "TimeSpan", "Element", "Dynamic" })
            CodeText.Contains("JsonLiteRead." + reader + "(ref r", run.Text);
        CodeText.Contains("JsonLiteRead.UInt64(ref r, global::Neemle.JsonLite.JsonLiteReadOptions.Default)", run.Text);
        CodeText.Contains("WriteStringValue(\"A\")", run.Text);
    }

    [Fact]
    public void A_constructor_is_chosen_by_its_marker_and_its_defaults_are_written_as_typed_literals()
    {
        const string source = """
            [assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.Marked))]
            [assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.StjMarked))]
            [assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.Skipped))]
            [assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.Copyable))]
            namespace App;
            public enum Level { Low, High }
            public sealed class Marked
            {
                [System.Obsolete("not this one")] public Marked() : this(0) { }
                [Neemle.JsonLite.JsonLiteConstructor]
                public Marked(int a, string? s = null, char c = 'x', bool b = true, float f = 1.5f, double d = 2.5, decimal m = 3.5m,
                    int? n = 5, Level level = Level.High, string t = "t", long l = 7, bool no = false)
                {
                    A = a; S = s; C = c; B = b; F = f; D = d; M = m; N = n; Level = level; T = t; L = l; No = no;
                }
                public int A { get; }
                public string? S { get; }
                public char C { get; }
                public bool B { get; }
                public float F { get; }
                public double D { get; }
                public decimal M { get; }
                public int? N { get; }
                public Level Level { get; }
                public string T { get; }
                public long L { get; }
                public bool No { get; }
            }
            public sealed class StjMarked
            {
                public StjMarked() { }
                [System.Text.Json.Serialization.JsonConstructor] public StjMarked(int a) => A = a;
                public int A { get; }
            }
            public sealed class Skipped
            {
                public Skipped(int a, int b = 3, int c = 4) { C = a + b + c; }
                [Neemle.JsonLite.JsonLiteIgnore] public int A { get; set; }
                [System.Text.Json.Serialization.JsonIgnore] public int B { get; set; }
                public int C { get; }
            }
            public record Copyable(int A)
            {
                public Copyable(Copyable other) => A = other.A;
            }
            """;
        var run = Run(source);
        Assert.Empty(run.Diagnostics);
        var problems = run.Output.GetDiagnostics().Where(d => d.Severity >= DiagnosticSeverity.Warning).ToList();
        Assert.True(problems.Count == 0, string.Join("\n", problems) + "\n" + run.Text);
        foreach (var literal in new[] { "(char)('x')", "(float)(1.5F)", "(double)(2.5D)", "(decimal)(3.5M)", "(int)(5)",
                     "(global::App.Level)(1)", "\"t\"", "(long)(7)", "default!", "(int)(3)" })
            CodeText.Contains(literal, run.Text);
        CodeText.Contains("new global::App.StjMarked(a0)", run.Text);
    }

    [Fact]
    public void A_struct_from_metadata_without_a_parameterless_constructor_is_read_through_its_default()
    {
        var library = CSharpCompilation.Create("Struct.Library",
            new[] { CSharpSyntaxTree.ParseText("namespace Lib; public struct Point { public Point(int x) => X = x; public int X { get; set; } }") },
            References, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var image = new MemoryStream();
        Assert.True(library.Emit(image).Success);
        var run = Run("[assembly: Neemle.JsonLite.JsonLiteRoot(typeof(Lib.Point))]", "Fixture.Assembly", MetadataReference.CreateFromImage(image.ToArray()));
        Assert.Empty(run.Diagnostics);
        CodeText.Contains("new global::Lib.Point()", run.Text);
        Assert.Empty(run.Output.GetDiagnostics().Where(d => d.Severity >= DiagnosticSeverity.Warning));
    }

    [Fact]
    public void A_struct_whose_parameterless_constructor_is_not_public_is_read_through_its_public_one()
    {
        // C# refuses a private parameterless struct constructor (CS8958), but the generator still runs on such code.
        const string source = """
            [assembly: Neemle.JsonLite.JsonLiteRoot(typeof(Odd))]
            public struct Odd
            {
                private Odd() => A = 1;
                public Odd(int a) => A = a;
                public int A { get; set; }
            }
            """;
        var run = Run(source);
        Assert.Empty(run.Diagnostics);
        CodeText.Contains("new global::Odd(a0)", run.Text);
    }

    [Theory]
    [InlineData("more than one constructor", "public sealed class Root { [Neemle.JsonLite.JsonLiteConstructor] public Root(int a) { } [System.Text.Json.Serialization.JsonConstructor] public Root(long a) { } public int A { get; set; } }")]
    [InlineData("no public constructor", "public sealed class Root { private Root() { } public int A { get; set; } }")]
    [InlineData("not accessible", "public sealed class Root { public Root() { } [Neemle.JsonLite.JsonLiteConstructor] private Root(int a) { } public int A { get; set; } }")]
    [InlineData("does not have the type of its property", "public sealed class Root { public Root(long a) { } public int A { get; } }")]
    public void A_constructor_json_lite_cannot_use_is_reported(string reason, string source)
    {
        var run = Run("[assembly: Neemle.JsonLite.JsonLiteRoot(typeof(Root))]\n" + source);
        Assert.Contains(run.Diagnostics, d => d.Id == "JSONLITE003" && d.GetMessage().Contains(reason));
    }

    [Fact]
    public void Members_follow_their_accessors_ignore_conditions_and_unmapped_handling()
    {
        const string source = """
            [assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.Strict))]
            [assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.Loose))]
            [assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.StjStrict))]
            [assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.StjLoose))]
            namespace App;
            [Neemle.JsonLite.JsonLiteDisallowUnmapped]
            public sealed class Strict
            {
                public int Get { get; } = 1;
                public int Set { get; set; }
            }
            public sealed class Loose
            {
                public int Get { get; } = 1;
                public int Init { get; init; }
                [System.Text.Json.Serialization.JsonRequired] public int Need { get; set; }
                [Neemle.JsonLite.JsonLiteRequired] public int Need2 { get; set; }
                [Neemle.JsonLite.JsonLiteIgnore(Neemle.JsonLite.JsonLiteIgnoreCondition.WhenWritingNull)] public int Plain { get; set; }
                [Neemle.JsonLite.JsonLiteIgnore(Neemle.JsonLite.JsonLiteIgnoreCondition.WhenWritingNull)] public int? Maybe { get; set; }
                [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.Never)] public int Kept { get; set; }
                [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.Always)] public int Gone { get; set; }
            }
            [System.Text.Json.Serialization.JsonUnmappedMemberHandling(System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow)]
            public sealed class StjStrict { public int A { get; set; } }
            [System.Text.Json.Serialization.JsonUnmappedMemberHandling(System.Text.Json.Serialization.JsonUnmappedMemberHandling.Skip)]
            public sealed class StjLoose { public int A { get; set; } }
            """;
        var run = Run(source);
        Assert.Empty(run.Diagnostics);
        var problems = run.Output.GetDiagnostics().Where(d => d.Severity >= DiagnosticSeverity.Warning).ToList();
        Assert.True(problems.Count == 0, string.Join("\n", problems) + "\n" + run.Text);
        CodeText.Contains("JsonLiteRead.Unmapped(ref r, \"App.Strict\")", run.Text);
        CodeText.Contains("JsonLiteRead.Unmapped(ref r, \"App.StjStrict\")", run.Text);
        CodeText.DoesNotContain("JsonLiteRead.Unmapped(ref r, \"App.StjLoose\")", run.Text);
        CodeText.Contains("MissingRequired(\"App.Loose\", \"need2\")", run.Text);
        CodeText.Contains("if (v.Maybe != null)", run.Text);
        CodeText.Contains("WritePropertyName(\"plain\")", run.Text);
        CodeText.Contains("WritePropertyName(\"kept\")", run.Text);
        CodeText.DoesNotContain("WritePropertyName(\"gone\")", run.Text);
    }

    [Fact]
    public void A_member_without_a_public_getter_or_with_an_ignore_condition_json_lite_does_not_know_is_reported()
    {
        const string source = """
            [assembly: Neemle.JsonLite.JsonLiteRoot(typeof(Root))]
            public sealed class Root
            {
                public int A { set { } }
                public int B { private get; set; }
                [Neemle.JsonLite.JsonLiteIgnore(Condition = (Neemle.JsonLite.JsonLiteIgnoreCondition)42)] public int C { get; set; }
            }
            """;
        var run = Run(source);
        Assert.Equal(2, run.Diagnostics.Count(d => d.Id == "JSONLITE001" && d.GetMessage().Contains("no public getter")));
        Assert.Contains(run.Diagnostics, d => d.Id == "JSONLITE004" && d.GetMessage().Contains("Condition = "));
    }

    [Fact]
    public void A_member_that_reuses_the_name_of_an_ignored_one_takes_its_slot_and_only_the_first_does()
    {
        const string source = """
            [assembly: Neemle.JsonLite.JsonLiteRoot(typeof(Root))]
            public sealed class Root
            {
                [System.Text.Json.Serialization.JsonIgnore] public int A { get; set; }
                public int B { get; set; }
                [System.Text.Json.Serialization.JsonPropertyName("a")] public int C { get; set; }
                [System.Text.Json.Serialization.JsonPropertyName("a")] public int D { get; set; }
            }
            """;
        var run = Run(source);
        Assert.Contains(run.Diagnostics, d => d.Id == "JSONLITE006");
        var c = run.Text.IndexOf("WritePropertyName(\"a\")", StringComparison.Ordinal);
        Assert.True(c >= 0 && c < run.Text.IndexOf("WritePropertyName(\"b\")", StringComparison.Ordinal), run.Text);
    }

    [Fact]
    public void Enum_names_come_from_a_configured_marker_a_converter_or_a_member_name_attribute_under_declared_naming()
    {
        const string source = """
            [assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.Painted))]
            namespace App;
            [System.AttributeUsage(System.AttributeTargets.All)] public sealed class MarkerAttribute : System.Attribute { }
            public enum Tone { [System.Text.Json.Serialization.JsonStringEnumMemberName("warm")] Warm, Cold, Alias = 0 }
            public sealed class Painted
            {
                [Marker] public Tone Tone { get; set; }
                [System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter))] public Tone Other { get; set; }
            }
            """;
        var run = Run(source, ("JsonLiteStringEnumAttributes", "App.MarkerAttribute"), ("JsonLiteNaming", "asdeclared"));
        Assert.Empty(run.Diagnostics);
        CodeText.Contains("WriteStringValue(\"warm\")", run.Text);
        CodeText.Contains("WritePropertyName(\"Tone\")", run.Text);
        CodeText.DoesNotContain("Alias", run.Text);
    }

    [Theory]
    [InlineData("Pascal")]
    [InlineData("5")]
    public void An_unrecognised_naming_is_reported_with_the_values_it_takes(string naming)
    {
        var run = Run(SupportedSource, ("JsonLiteNaming", naming), ("JsonLiteEnumStyle", "Words"));
        Assert.Contains(run.Diagnostics, d => d.Id == "JSONLITE008" && d.GetMessage().Contains(naming) && d.GetMessage().Contains("CamelCase or AsDeclared"));
        Assert.Contains(run.Diagnostics, d => d.Id == "JSONLITE008" && d.GetMessage().Contains("Number or String"));
    }

    [Fact]
    public void Types_with_no_JSON_shape_are_reported_once_each()
    {
        const string source = """
            [assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.Odd))]
            [assembly: Neemle.JsonLite.JsonLiteRoot(typeof(object[]))]
            [assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.Flagged[]))]
            [assembly: Neemle.JsonLite.JsonLiteRoot(typeof(System.Version))]
            [assembly: Neemle.JsonLite.JsonLiteRoot(typeof(System.Action[]))]
            namespace App;
            [System.Flags] public enum Flagged { A = 1, B = 2 }
            [Neemle.JsonLite.JsonLiteRoot] public ref struct Ref { public int A; }
            [Neemle.JsonLite.JsonLiteRoot] public static class Static { }
            public sealed class Odd
            {
                public dynamic? D { get; set; }
                public Missing? M { get; set; }
                public object? A { get; set; }
                public object? B { get; set; }
                public System.Half? H { get; set; }
                public object[]? Arr { get; set; }
                public System.Collections.Generic.List<object>? L { get; set; }
                public System.Collections.Generic.Dictionary<string, object>? Map { get; set; }
            }
            """;
        var run = Run(source, ("JsonLiteEnumStyle", "String"));
        var unsupported = run.Diagnostics.Where(d => d.Id == "JSONLITE001").Select(d => d.GetMessage()).ToList();
        Assert.Contains(unsupported, m => m.Contains("dynamic"));
        Assert.Contains(unsupported, m => m.Contains("Missing"));
        Assert.Contains(unsupported, m => m.Contains("System.Half"));
        Assert.Contains(unsupported, m => m.Contains("App.Ref"));
        Assert.Contains(unsupported, m => m.Contains("App.Static"));
        Assert.Contains(unsupported, m => m.Contains("System.Version"));
        Assert.Contains(run.Diagnostics, d => d.Id == "JSONLITE001" && d.Location == Location.None);
        Assert.Contains(run.Diagnostics, d => d.Id == "JSONLITE005");
    }

    [Fact]
    public void Pointers_and_function_pointers_have_no_JSON_shape()
    {
        var compilation = Compile("public unsafe sealed class Raw { public int* P { get; set; } public delegate*<void> F { get; set; } }", allowUnsafe: true);
        var plan = JsonLiteEmitter.Plan(compilation, new[] { Type(compilation, "Raw") }, null!);
        Assert.Equal(2, plan.Diagnostics.Count(d => d.Id == "JSONLITE001"));
        Assert.Contains("global::Raw", plan.RegisteredTypes);
    }

    [Fact]
    public void An_open_generic_root_is_refused_however_deep_its_type_parameter_sits()
    {
        var compilation = Compile("""
            public sealed class Box<T> { public T? Value { get; set; } }
            public sealed class Outer<T> { public sealed class Inner { public int A { get; set; } } }
            public sealed class Holder { private sealed class Secret { } }
            """);
        var parameter = Type(compilation, "Box`1").TypeParameters[0];
        var inner = Type(compilation, "Outer`1").GetTypeMembers("Inner")[0];
        var secret = Type(compilation, "Holder").GetTypeMembers("Secret")[0];
        var roots = new ITypeSymbol[]
        {
            parameter, compilation.CreateArrayTypeSymbol(parameter), inner,
            compilation.CreatePointerTypeSymbol(compilation.GetSpecialType(SpecialType.System_Int32)),
            compilation.CreateArrayTypeSymbol(secret),
        };
        var plan = JsonLiteEmitter.Plan(compilation, roots, JsonLiteEmitOptions.Default);
        Assert.Equal(3, plan.Diagnostics.Count(d => d.Id == "JSONLITE007"));
        Assert.Contains(plan.Diagnostics, d => d.Id == "JSONLITE001" && d.GetMessage().Contains("int*"));
        Assert.Contains(plan.Diagnostics, d => d.Id == "JSONLITE002" && d.Location == Location.None);
        Assert.True(plan.IsEmpty);
    }

    [Fact]
    public void An_adapter_writes_and_reads_its_type_through_the_codecs_of_its_type_arguments()
    {
        const string source = """
            namespace App;
            public enum Level { Low, High }
            public sealed class Wrap<T> { public T? Value { get; set; } }
            public sealed class Money { public decimal Amount { get; set; } }
            public static class Adapters
            {
                public static void WriteWrap<T>(System.Text.Json.Utf8JsonWriter w, Wrap<T> v, Neemle.JsonLite.JsonWriteHandler<T> write) => write(w, v.Value!);
                public static Wrap<T> ReadWrap<T>(ref System.Text.Json.Utf8JsonReader r, Neemle.JsonLite.JsonLiteReadOptions o, Neemle.JsonLite.JsonReadHandler<T> read) => new() { Value = read(ref r, o) };
                public static void WriteMoney(System.Text.Json.Utf8JsonWriter w, Money v) => w.WriteNumberValue(v.Amount);
                public static Money ReadMoney(ref System.Text.Json.Utf8JsonReader r, Neemle.JsonLite.JsonLiteReadOptions o) => new() { Amount = r.GetDecimal() };
            }
            public sealed class Root
            {
                public Wrap<int>? A { get; set; }
                public Money? M { get; set; }
                public Wrap<object>? Bad { get; set; }
                [System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter))] public Level L { get; set; }
            }
            """;
        var compilation = Compile(source);
        var options = new JsonLiteEmitOptions
        {
            HonorJsonConverterAttribute = false,
            Adapters = ImmutableDictionary.CreateRange(StringComparer.Ordinal, new[]
            {
                KeyValuePair.Create("App.Wrap`1", new JsonLiteAdapter("App.Adapters.WriteWrap", "App.Adapters.ReadWrap")),
                KeyValuePair.Create("App.Money", new JsonLiteAdapter("App.Adapters.WriteMoney", "App.Adapters.ReadMoney")),
            }),
        };
        var plan = JsonLiteEmitter.Plan(compilation, new[] { Type(compilation, "App.Root") }, options);
        Assert.Equal("JSONLITE001", Assert.Single(plan.Diagnostics).Id);
        var text = JsonLiteEmitter.Render(plan, "Gen");
        Assert.True(text.Contains("App.Adapters.WriteWrap<int>(w, v, W_int_") && text.Contains("App.Adapters.ReadMoney(ref r, o)"), text);
        CodeText.DoesNotContain("WriteStringValue", text);
        var built = compilation.AddSyntaxTrees(CSharpSyntaxTree.ParseText(text, new CSharpParseOptions(LanguageVersion.Preview)));
        var problems = built.GetDiagnostics().Where(d => d.Severity >= DiagnosticSeverity.Warning).ToList();
        Assert.True(problems.Count == 0, string.Join("\n", problems) + "\n" + text);
    }

    [Fact]
    public void Roots_are_collected_without_configured_attribute_names_and_an_unresolved_type_is_not_a_root()
    {
        var compilation = Compile("""
            [assembly: Neemle.JsonLite.JsonLiteRoot(typeof(Root))]
            [System.AttributeUsage(System.AttributeTargets.All)] public sealed class MarkAttribute : System.Attribute { }
            public sealed class Root { [Mark] public Missing M { get; set; } }
            """);
        Assert.Equal("global::Root", CodeText.Display(Assert.Single(JsonLiteRoots.Collect(compilation, null!))));
        Assert.Equal("global::Root", CodeText.Display(Assert.Single(JsonLiteRoots.Collect(compilation, new[] { "MarkAttribute" }))));
    }

    [Theory]
    [InlineData(null, "Neemle.JsonLite.Generated.Assembly")]
    [InlineData("", "Neemle.JsonLite.Generated._")]
    [InlineData("1st.Lib", "Neemle.JsonLite.Generated._1st_Lib")]
    [InlineData("Café", "Neemle.JsonLite.Generated.Caf_")]
    public void The_default_namespace_is_a_valid_identifier_made_from_the_assembly_name(string? assembly, string expected) =>
        Assert.Equal(expected, JsonLiteEmitter.DefaultNamespace(CSharpCompilation.Create(assembly)));

    [Fact]
    public void Plans_are_equal_when_their_types_and_diagnostics_are()
    {
        var compilation = Compile("public sealed class A { public int X { get; set; } } public sealed class B { public string? Y { get; set; } }");
        JsonLitePlan Plan(string root, JsonLiteEmitOptions options) => JsonLiteEmitter.Plan(compilation, new[] { Type(compilation, root) }, options);
        var invalid = JsonLiteEmitOptions.FromBuildProperties(new Options(new() { ["build_property.JsonLiteNaming"] = "Pascal" }).GlobalOptions);
        var first = Plan("A", JsonLiteEmitOptions.Default);
        var second = Plan("A", JsonLiteEmitOptions.Default);
        Assert.True(first.Equals((object)second));
        Assert.Equal(first.GetHashCode(), second.GetHashCode());
        Assert.False(first.Equals(null));
        Assert.False(first.Equals(Plan("B", JsonLiteEmitOptions.Default)));
        Assert.False(first.Equals(Plan("A", invalid)));
    }

    [Fact]
    public void A_sequence_compares_and_hashes_by_its_items()
    {
        var items = new Seq<string?>(new[] { "a", null });
        Assert.True(items.Equals((object)new Seq<string?>(new[] { "a", null })));
        Assert.False(items.Equals((object)"a"));
        Assert.Equal(items.GetHashCode(), new Seq<string?>(new[] { "a", null }).GetHashCode());
        Assert.Equal(17, default(Seq<string>).GetHashCode());
        var walked = new List<object?>();
        foreach (var item in (System.Collections.IEnumerable)items) walked.Add(item);
        Assert.Equal(new object?[] { "a", null }, walked);
    }

    [Fact]
    public void A_shape_kind_the_code_writer_does_not_know_is_refused()
    {
        var shape = new TypeShape("X", "global::X", (ShapeKind)99, false, "", default, default, default, default, false, "", "", "", true);
        var plan = new JsonLitePlan(ImmutableArray.Create(shape), ImmutableArray<Diagnostic>.Empty);
        var writer = new CodeWriter(plan);
        Assert.Throws<InvalidOperationException>(() => writer.Write(shape));
        Assert.Throws<InvalidOperationException>(() => writer.Read(shape));
    }

    private static string ProjectDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Tests.csproj")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("The test project directory is not above " + AppContext.BaseDirectory);
    }

    private static CSharpCompilation Compile(string source, bool allowUnsafe = false) =>
        CSharpCompilation.Create("Fixture.Assembly",
            new[] { CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Preview)) },
            References,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable,
                allowUnsafe: allowUnsafe));

    private static INamedTypeSymbol Type(Compilation compilation, string metadataName) =>
        compilation.GetTypeByMetadataName(metadataName) ?? throw new InvalidOperationException(metadataName);
}
