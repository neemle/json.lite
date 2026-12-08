using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Xunit;

namespace Neemle.JsonLite.Tests;

// JSON-5: the name, required, string-enum and converter attributes (and the attributes json.lite reports) of a property slot
// are read from the most derived declaration of the slot that carries one, as the ignore attribute is since JSON-2. Every
// theory below is a chain of three declarations (Top virtual, Mid override, Leaf override), each of which carries the
// attribute or not.
public sealed partial class GeneratorTests
{
    private const string LiteName = "Neemle.JsonLite.JsonLiteName";
    private const string StjName = "System.Text.Json.Serialization.JsonPropertyName";
    private const string StjStringEnum = "[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter))]";
    private const string CustomConverter = "[System.Text.Json.Serialization.JsonConverter(typeof(App.Conv))]";
    private const string Kinds = """
        public enum E { A, B }
        public sealed class Conv : System.Text.Json.Serialization.JsonConverter<E>
        {
            public override E Read(ref System.Text.Json.Utf8JsonReader r, System.Type t, System.Text.Json.JsonSerializerOptions o) => E.A;
            public override void Write(System.Text.Json.Utf8JsonWriter w, E v, System.Text.Json.JsonSerializerOptions o) { }
        }
        """;

    private static RunResult Chain(string top, string mid, string leaf, string type = "int", string extra = "", params (string Key, string Value)[] properties) =>
        Run("[assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.Leaf))]\nnamespace App;\n"
            + $"public class Top {{ {top} public virtual {type} P {{ get; set; }} }}\n"
            + $"public class Mid : Top {{ {mid} public override {type} P {{ get; set; }} }}\n"
            + $"public sealed class Leaf : Mid {{ {leaf} public override {type} P {{ get; set; }} }}\n" + Kinds + "\n" + extra, properties);

    private static void NoErrors(RunResult run)
    {
        Assert.Null(run.Exception);
        var errors = run.Output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
        Assert.True(errors.Count == 0, string.Join("\n", errors) + "\n" + run.Text);
    }

    private sealed record Wire(string Json, string? ReadFailure);

    // Loads the generated codec of a type and runs it: the JSON a default instance is written as, and what reading the input does.
    private static Wire OnTheWire(RunResult run, string typeName, string input)
    {
        using var image = new MemoryStream();
        Assert.True(run.Output.Emit(image).Success, run.Text);
        var context = new AssemblyLoadContext(null, isCollectible: true);
        try
        {
            image.Position = 0;
            var assembly = context.LoadFromStream(image);
            RuntimeHelpers.RunModuleConstructor(assembly.ManifestModule.ModuleHandle);
            var type = assembly.GetType(typeName)!;
            var json = (string)typeof(JsonCodec).GetMethod("Write")!.MakeGenericMethod(type).Invoke(null, new[] { Activator.CreateInstance(type) })!;
            string? failure = null;
            try
            {
                typeof(JsonCodec).GetMethod("Read")!.MakeGenericMethod(type).Invoke(null, new object[] { input });
            }
            catch (TargetInvocationException e)
            {
                failure = e.InnerException!.GetType().Name;
            }
            return new Wire(json, failure);
        }
        finally
        {
            context.Unload();
        }
    }

    private static string Name(string attribute, string name) => $"[{attribute}(\"{name}\")]";

    [Theory]
    // The reported shape: the name sits on the override and not on the virtual member.
    [InlineData("", "", "", "p")]
    [InlineData("a", "", "", "a")]
    [InlineData("", "b", "", "b")]
    [InlineData("", "", "c", "c")]
    // Of a chain of three that all carry one, the most derived wins; a declaration that carries none defers to the next base one.
    [InlineData("a", "b", "c", "c")]
    [InlineData("a", "b", "", "b")]
    [InlineData("a", "", "c", "c")]
    [InlineData("", "b", "c", "c")]
    public void The_name_of_a_property_is_that_of_the_most_derived_declaration_that_carries_one(string top, string mid, string leaf, string expected)
    {
        string Attribute(string name) => name.Length == 0 ? "" : Name(LiteName, name);
        var run = Chain(Attribute(top), Attribute(mid), Attribute(leaf));
        Assert.Empty(run.Diagnostics);
        NoErrors(run);
        CodeText.Contains($"WritePropertyName(\"{expected}\")", run.Text);
        Assert.Single(Regex.Matches(run.Text, "WritePropertyName\\("));
        Assert.Contains($"\"{expected}\":0", OnTheWire(run, "App.Leaf", "{}").Json);
    }

    [Fact]
    public void The_name_attributes_of_one_slot_may_be_of_different_kinds_and_the_most_derived_declaration_decides()
    {
        // json.lite's own attribute at the root, System.Text.Json's on the override: declaration precedence comes first, the
        // order of the option list breaks a tie only between attributes of the winning declaration.
        var run = Chain(Name(LiteName, "a"), Name(StjName, "b"), "");
        Assert.Empty(run.Diagnostics);
        CodeText.Contains("WritePropertyName(\"b\")", run.Text);
        CodeText.DoesNotContain("WritePropertyName(\"a\")", run.Text);
        var both = Chain("", "", Name(StjName, "s") + Name(LiteName, "l"));
        CodeText.Contains("WritePropertyName(\"l\")", both.Text);
        CodeText.DoesNotContain("WritePropertyName(\"s\")", both.Text);
    }

    [Fact]
    public void A_name_attribute_without_a_string_carries_no_name_and_defers_to_the_next_base_declaration()
    {
        const string alias = """
            [System.AttributeUsage(System.AttributeTargets.Property)]
            public sealed class AliasAttribute : System.Attribute { public AliasAttribute(string name) { } public AliasAttribute(int number) { } }
            """;
        var run = Chain("[Alias(\"a\")]", "[Alias(\"b\")]", "[Alias(5)]", "int", alias, ("JsonLiteNameAttributes", "App.AliasAttribute"));
        Assert.Empty(run.Diagnostics);
        CodeText.Contains("WritePropertyName(\"b\")", run.Text);
        CodeText.DoesNotContain("WritePropertyName(\"p\")", run.Text);
    }

    [Theory]
    [InlineData("", "", "", false)]
    [InlineData("[Neemle.JsonLite.JsonLiteRequired]", "", "", true)]
    [InlineData("", "[Neemle.JsonLite.JsonLiteRequired]", "", true)]
    [InlineData("", "", "[Neemle.JsonLite.JsonLiteRequired]", true)]
    [InlineData("", "[System.Text.Json.Serialization.JsonRequired]", "", true)]
    [InlineData("", "", "[System.Text.Json.Serialization.JsonRequired]", true)]
    [InlineData("[Neemle.JsonLite.JsonLiteRequired]", "[System.Text.Json.Serialization.JsonRequired]", "[Neemle.JsonLite.JsonLiteRequired]", true)]
    public void A_required_marker_on_any_declaration_of_the_chain_makes_the_member_required(string top, string mid, string leaf, bool required)
    {
        var run = Chain(top, mid, leaf);
        Assert.Empty(run.Diagnostics);
        NoErrors(run);
        if (required) CodeText.Contains("MissingRequired(\"App.Leaf\", \"p\")", run.Text);
        else CodeText.DoesNotContain("MissingRequired", run.Text);
        Assert.Equal(required ? "JsonLiteException" : null, OnTheWire(run, "App.Leaf", "{}").ReadFailure);
    }

    [Theory]
    [InlineData("", "", "", false)]
    [InlineData("[Neemle.JsonLite.JsonLiteStringEnum]", "", "", true)]
    [InlineData("", "[Neemle.JsonLite.JsonLiteStringEnum]", "", true)]
    [InlineData("", "", "[Neemle.JsonLite.JsonLiteStringEnum]", true)]
    [InlineData("[Neemle.JsonLite.JsonLiteStringEnum]", "[Neemle.JsonLite.JsonLiteStringEnum]", "[Neemle.JsonLite.JsonLiteStringEnum]", true)]
    public void A_string_enum_marker_on_any_declaration_of_the_chain_writes_the_enum_as_text(string top, string mid, string leaf, bool text)
    {
        var run = Chain(top, mid, leaf, "E");
        Assert.Empty(run.Diagnostics);
        NoErrors(run);
        Assert.Contains(text ? "\"p\":\"A\"" : "\"p\":0", OnTheWire(run, "App.Leaf", "{}").Json);
    }

    // The converter is a kind of its own and its value matters: the string enum converter marks a string enum, any other
    // converter is reported (JSONLITE004), so the most derived [JsonConverter] decides which of the two the member is.
    [Theory]
    [InlineData("", "", "", "none")]
    [InlineData(StjStringEnum, "", "", "text")]
    [InlineData("", StjStringEnum, "", "text")]
    [InlineData("", "", StjStringEnum, "text")]
    [InlineData(CustomConverter, "", "", "reported")]
    [InlineData("", CustomConverter, "", "reported")]
    [InlineData("", "", CustomConverter, "reported")]
    [InlineData(StjStringEnum, CustomConverter, "", "reported")]
    [InlineData(CustomConverter, StjStringEnum, "", "text")]
    [InlineData(StjStringEnum, CustomConverter, StjStringEnum, "text")]
    [InlineData(CustomConverter, StjStringEnum, CustomConverter, "reported")]
    [InlineData(StjStringEnum, StjStringEnum, CustomConverter, "reported")]
    public void The_most_derived_converter_decides_whether_the_member_is_a_string_enum_or_is_reported(string top, string mid, string leaf, string outcome)
    {
        var run = Chain(top, mid, leaf, "E");
        Assert.Null(run.Exception);
        var reports = run.Diagnostics.Where(d => d.Id == "JSONLITE004").ToList();
        Assert.Equal(outcome == "reported" ? 1 : 0, reports.Count);
        Assert.All(reports, d => Assert.Contains("JsonConverter", d.GetMessage(), StringComparison.Ordinal));
        if (outcome == "reported") return;
        NoErrors(run);
        Assert.Contains(outcome == "text" ? "\"p\":\"A\"" : "\"p\":0", OnTheWire(run, "App.Leaf", "{}").Json);
    }

    [Theory]
    [InlineData("", "", "", 0)]
    [InlineData("[System.Text.Json.Serialization.JsonPropertyOrder(1)]", "", "", 1)]
    [InlineData("", "[System.Text.Json.Serialization.JsonPropertyOrder(1)]", "", 1)]
    [InlineData("", "", "[System.Text.Json.Serialization.JsonPropertyOrder(1)]", 1)]
    [InlineData("[System.Text.Json.Serialization.JsonPropertyOrder(1)]", "[System.Text.Json.Serialization.JsonPropertyOrder(2)]", "[System.Text.Json.Serialization.JsonPropertyOrder(3)]", 1)]
    public void An_attribute_json_lite_does_not_support_is_reported_once_wherever_the_chain_carries_it(string top, string mid, string leaf, int reported)
    {
        var run = Chain(top, mid, leaf);
        Assert.Null(run.Exception);
        var reports = run.Diagnostics.Where(d => d.Id == "JSONLITE004").ToList();
        Assert.Equal(reported, reports.Count);
        Assert.All(reports, d => Assert.Contains("JsonPropertyOrderAttribute", d.GetMessage(), StringComparison.Ordinal));
    }

    [Fact]
    public void An_unsupported_attribute_on_an_override_is_reported_at_the_declaration_the_slot_is_rooted_at()
    {
        // A stated limitation: the location is the root declaration (the virtual member, line 3), not the attribute.
        var run = Chain("", "", "[System.Text.Json.Serialization.JsonPropertyOrder(1)]");
        var report = Assert.Single(run.Diagnostics, d => d.Id == "JSONLITE004");
        Assert.Equal(2, report.Location.GetLineSpan().StartLinePosition.Line);
    }

    [Fact]
    public void Two_different_unsupported_attributes_on_different_declarations_are_both_reported()
    {
        var run = Chain("[System.Text.Json.Serialization.JsonInclude]", "[System.Text.Json.Serialization.JsonPropertyOrder(1)]", "");
        var names = run.Diagnostics.Where(d => d.Id == "JSONLITE004").Select(d => d.GetMessage()).ToList();
        Assert.Equal(2, names.Count);
        Assert.Contains(names, m => m.Contains("JsonIncludeAttribute", StringComparison.Ordinal));
        Assert.Contains(names, m => m.Contains("JsonPropertyOrderAttribute", StringComparison.Ordinal));
    }

    // FULL-pass finding F1 (refuted, kept as a guard): an unsupported attribute repeated on the winning declaration is one report,
    // as it was when the root carried it twice (the planner folds identical reports).
    [Fact]
    public void An_unsupported_attribute_repeated_on_the_winning_declaration_is_reported_once()
    {
        var run = Run("""
            [assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.Leaf))]
            namespace System.Text.Json.Serialization
            {
                [System.AttributeUsage(System.AttributeTargets.Property, AllowMultiple = true)]
                public sealed class JsonPropertyOrderAttribute : System.Attribute { public JsonPropertyOrderAttribute(int order) { } }
            }
            namespace App
            {
                public class Top { [System.Text.Json.Serialization.JsonPropertyOrder(1)] public virtual int P { get; set; } }
                public class Mid : Top { [System.Text.Json.Serialization.JsonPropertyOrder(2)] [System.Text.Json.Serialization.JsonPropertyOrder(3)] public override int P { get; set; } }
                public sealed class Leaf : Mid { public override int P { get; set; } }
            }
            """);
        Assert.Null(run.Exception);
        Assert.True(run.Diagnostics.Count(d => d.Id == "JSONLITE004") == 1, string.Join("\n", run.Diagnostics) + "\n" + string.Join("\n", run.Output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error)));
    }

    // QA finding F1 of round 2: the reports of one declaration come in the order its attributes are written, as they did when
    // only the root was read; across a chain the most derived declaration's come first. This is the order of the reports of the
    // unsupported and converter checks only (an unreadable ignore condition is reported earlier, while the slot is resolved, as before).
    private const string Order = "[System.Text.Json.Serialization.JsonPropertyOrder(1)]";

    private static string[] Reports(RunResult run) =>
        run.Diagnostics.Where(d => d.Id == "JSONLITE004").Select(d => d.GetMessage().Contains("JsonConverter", StringComparison.Ordinal) ? "converter" : "order").ToArray();

    [Theory]
    [InlineData(CustomConverter + Order, "converter,order")]
    [InlineData(Order + CustomConverter, "order,converter")]
    public void The_reports_of_one_declaration_keep_the_order_its_attributes_are_written_in(string attributes, string expected)
    {
        var run = Run("[assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.Leaf))]\nnamespace App;\n"
            + $"public sealed class Leaf {{ {attributes} public E P {{ get; set; }} }}\n" + Kinds);
        Assert.Null(run.Exception);
        Assert.Equal(expected, string.Join(",", Reports(run)));
    }

    [Theory]
    // The most derived declaration's reports come first, then those of the next base declaration that adds a kind.
    [InlineData("", "", CustomConverter + Order, "converter,order")]
    [InlineData(Order, "", CustomConverter, "converter,order")]
    [InlineData(CustomConverter, "", Order, "order,converter")]
    [InlineData(CustomConverter + Order, "", "", "converter,order")]
    [InlineData(Order + CustomConverter, "", "", "order,converter")]
    [InlineData(Order, CustomConverter, "", "converter,order")]
    public void The_reports_of_a_chain_come_most_derived_declaration_first(string top, string mid, string leaf, string expected)
    {
        var run = Chain(top, mid, leaf, "E");
        Assert.Null(run.Exception);
        Assert.Equal(expected, string.Join(",", Reports(run)));
    }

    // QA finding F3 of round 2: an empty name is a name, on the root as on an override (main writes "" for a root declaration).
    [Theory]
    [InlineData("[Neemle.JsonLite.JsonLiteName(\"\")]", "", "", "")]
    [InlineData("", "", "[Neemle.JsonLite.JsonLiteName(\"\")]", "")]
    [InlineData("[Neemle.JsonLite.JsonLiteName(\"a\")]", "", "[Neemle.JsonLite.JsonLiteName(\"\")]", "")]
    [InlineData("[Neemle.JsonLite.JsonLiteName(\"\")]", "", "[Neemle.JsonLite.JsonLiteName(\"c\")]", "c")]
    public void An_empty_name_attribute_is_a_name_on_whatever_declaration_carries_it(string top, string mid, string leaf, string expected)
    {
        var run = Chain(top, mid, leaf);
        Assert.Empty(run.Diagnostics);
        NoErrors(run);
        CodeText.Contains($"WritePropertyName(\"{expected}\")", run.Text);
    }

    [Fact]
    public void A_covariant_override_reads_its_attributes_by_the_same_rule_and_the_type_stays_the_root_declarations()
    {
        var run = Run("[assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.Kennel))]\nnamespace App;\n"
            + "public class Animal { public int Legs { get; set; } }\npublic sealed class Dog : Animal { public int Tail { get; set; } }\n"
            + "public class Home { [Neemle.JsonLite.JsonLiteName(\"a\")] public virtual Animal Pet { get; } = new(); }\n"
            + "public sealed class Kennel : Home { [Neemle.JsonLite.JsonLiteName(\"b\")] public override Dog Pet { get; } = new(); }\n");
        Assert.Empty(run.Diagnostics);
        NoErrors(run);
        CodeText.Contains("WritePropertyName(\"b\")", run.Text);
        CodeText.DoesNotContain("WritePropertyName(\"a\")", run.Text);
        CodeText.DoesNotContain("WritePropertyName(\"tail\")", run.Text);
    }

    // A member that hides the chain (new) starts a slot of its own and takes nothing from what it hides.
    [Theory]
    [InlineData("", "p", false, false)]
    [InlineData("[Neemle.JsonLite.JsonLiteName(\"leaf\")]", "leaf", false, false)]
    [InlineData("[Neemle.JsonLite.JsonLiteRequired]", "p", true, false)]
    [InlineData("[Neemle.JsonLite.JsonLiteStringEnum]", "p", false, true)]
    public void A_hiding_declaration_takes_no_attribute_from_the_chain_it_hides(string leaf, string name, bool required, bool text)
    {
        var run = Run("[assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.Leaf))]\nnamespace App;\n"
            + "public class Top { [Neemle.JsonLite.JsonLiteName(\"top\")] [Neemle.JsonLite.JsonLiteRequired] [Neemle.JsonLite.JsonLiteStringEnum] " + CustomConverter + " public virtual E P { get; set; } }\n"
            + "public class Mid : Top { [Neemle.JsonLite.JsonLiteName(\"mid\")] public override E P { get; set; } }\n"
            + "public sealed class Leaf : Mid { " + leaf + " public new E P { get; set; } }\n" + Kinds);
        Assert.Empty(run.Diagnostics);
        NoErrors(run);
        var wire = OnTheWire(run, "App.Leaf", "{}");
        Assert.Equal($"{{\"{name}\":{(text ? "\"A\"" : "0")}}}", wire.Json);
        Assert.Equal(required ? "JsonLiteException" : null, wire.ReadFailure);
    }

    [Fact]
    public void A_configured_attribute_of_two_kinds_is_read_for_each_kind_from_its_own_winning_declaration()
    {
        // JsonLiteName is also a string-enum marker here. The root carries it, so the member is a string enum; the name comes
        // from the override's JsonPropertyName, which is the most derived name attribute, not from the root's JsonLiteName.
        var run = Run("[assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.Leaf))]\nnamespace App;\n"
            + "public class Top { [Neemle.JsonLite.JsonLiteName(\"base\")] public virtual E P { get; set; } }\n"
            + "public sealed class Leaf : Top { [System.Text.Json.Serialization.JsonPropertyName(\"leaf\")] public override E P { get; set; } }\n" + Kinds,
            ("JsonLiteStringEnumAttributes", "Neemle.JsonLite.JsonLiteNameAttribute"));
        Assert.Empty(run.Diagnostics);
        NoErrors(run);
        Assert.Equal("{\"leaf\":\"A\"}", OnTheWire(run, "App.Leaf", "{}").Json);
    }

    [Fact]
    public void An_ignored_override_keeps_the_name_of_the_most_derived_name_and_reserves_it_in_the_order()
    {
        // Z and Late are declared after P in the base type. The ignored P is named "q" by its override, so Late (also "q")
        // is written in P's place, before Z; named "x" by the virtual member it would hold the place of "x" instead.
        var run = Run("[assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.Leaf))]\nnamespace App;\n"
            + "public class Top { [Neemle.JsonLite.JsonLiteName(\"x\")] public virtual int P { get; set; } public int Z { get; set; } [Neemle.JsonLite.JsonLiteName(\"q\")] public int Late { get; set; } }\n"
            + "public sealed class Leaf : Top { public int A { get; set; } [Neemle.JsonLite.JsonLiteIgnore] [Neemle.JsonLite.JsonLiteName(\"q\")] public override int P { get; set; } }\n");
        Assert.Empty(run.Diagnostics);
        NoErrors(run);
        Assert.Equal("{\"a\":0,\"q\":0,\"z\":0}", OnTheWire(run, "App.Leaf", "{}").Json);
    }

    [Fact]
    public void An_override_renamed_away_from_the_name_another_member_has_is_no_longer_a_duplicate_name()
    {
        var run = Run("[assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.Leaf))]\nnamespace App;\n"
            + "public class Top { [Neemle.JsonLite.JsonLiteName(\"z\")] public virtual int P { get; set; } public int Z { get; set; } }\n"
            + "public sealed class Leaf : Top { [Neemle.JsonLite.JsonLiteName(\"other\")] public override int P { get; set; } }\n");
        Assert.Empty(run.Diagnostics);
        NoErrors(run);
        Assert.Equal("{\"other\":0,\"z\":0}", OnTheWire(run, "App.Leaf", "{}").Json);
    }

    [Fact]
    public void A_name_on_an_override_that_another_member_already_has_is_a_duplicate_name()
    {
        var run = Run("[assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.Leaf))]\nnamespace App;\n"
            + "public class Top { public virtual int P { get; set; } public int Z { get; set; } }\n"
            + "public sealed class Leaf : Top { [Neemle.JsonLite.JsonLiteName(\"z\")] public override int P { get; set; } }\n");
        Assert.Contains(run.Diagnostics, d => d.Id == "JSONLITE006");
    }
    // The attribute axis of the shape grammar (JSON-5): which attribute kind, what each declaration of a chain of three
    // carries of it (nothing, one attribute or another of the same kind), whether the leaf overrides or hides, and whether the
    // leaf also carries an attribute of another kind (which must not change what the kind under test decides).
    private enum AttributeKind { Name, Required, StringEnum, Converter }

    private enum Cell { None, A, B }

    private sealed record AttributeAxis(AttributeKind Kind, Cell Top, Cell Mid, Cell Leaf, bool Hiding, bool Noise)
    {
        // The declarations that count for the slot, most derived first: a hiding leaf starts a slot of its own.
        private IEnumerable<(string Level, Cell Cell)> Declarations => Hiding
            ? new[] { ("leaf", Leaf) }
            : new[] { ("leaf", Leaf), ("mid", Mid), ("top", Top) };

        private (string Level, Cell Cell)? Winner => Declarations.Cast<(string, Cell)?>().FirstOrDefault(d => d!.Value.Item2 != Cell.None);

        public string ExpectedName => Kind == AttributeKind.Name ? Winner?.Level ?? "p" : Noise ? "noise" : "p";

        public bool ExpectedRequired => Kind == AttributeKind.Required ? Winner is not null : Noise && Kind == AttributeKind.Name;

        public bool ExpectedText => Kind switch
        {
            AttributeKind.StringEnum => Winner is not null,
            AttributeKind.Converter => Winner?.Cell == Cell.A,
            _ => false,
        };

        public bool ExpectedReport => Kind == AttributeKind.Converter && Winner?.Cell == Cell.B;

        public override string ToString() => $"{Kind}/{Top}/{Mid}/{Leaf}/{(Hiding ? "hiding" : "override")}/{(Noise ? "noise" : "alone")}";

        private string Attribute(string level, Cell cell) => (Kind, cell) switch
        {
            (_, Cell.None) => "",
            (AttributeKind.Name, Cell.A) => Name(LiteName, level),
            (AttributeKind.Name, _) => Name(StjName, level),
            (AttributeKind.Required, Cell.A) => "[Neemle.JsonLite.JsonLiteRequired]",
            (AttributeKind.Required, _) => "[System.Text.Json.Serialization.JsonRequired]",
            (AttributeKind.StringEnum, _) => "[Neemle.JsonLite.JsonLiteStringEnum]",
            (_, Cell.A) => StjStringEnum,
            _ => CustomConverter,
        };

        public string Source()
        {
            var noise = !Noise ? "" : Kind == AttributeKind.Name ? "[Neemle.JsonLite.JsonLiteRequired]" : "[Neemle.JsonLite.JsonLiteName(\"noise\")]";
            var leaf = Attribute("leaf", Leaf) + noise + (Hiding ? " public new E P { get; set; }" : " public override E P { get; set; }");
            return "[assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.Leaf))]\nnamespace App;\n"
                + $"public class Top {{ {Attribute("top", Top)} public virtual E P {{ get; set; }} }}\n"
                + $"public class Mid : Top {{ {Attribute("mid", Mid)} public override E P {{ get; set; }} }}\n"
                + $"public sealed class Leaf : Mid {{ {leaf} }}\n" + Kinds;
        }
    }

    private static IEnumerable<AttributeAxis> AttributeAxes()
    {
        foreach (var kind in Enum.GetValues<AttributeKind>())
        foreach (var top in Enum.GetValues<Cell>())
        foreach (var mid in Enum.GetValues<Cell>())
        foreach (var leaf in Enum.GetValues<Cell>())
        {
            // A string-enum marker is one attribute: there is no second kind of it to cross.
            if (kind == AttributeKind.StringEnum && (top == Cell.B || mid == Cell.B || leaf == Cell.B)) continue;
            foreach (var hiding in new[] { false, true })
            foreach (var noise in new[] { false, true })
                yield return new AttributeAxis(kind, top, mid, leaf, hiding, noise);
        }
    }
}
