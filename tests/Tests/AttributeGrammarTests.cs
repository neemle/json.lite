using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Neemle.JsonLite.Emit;
using Xunit;

namespace Neemle.JsonLite.Tests;

// JSON-3: the attribute grammar. Every attribute json.lite reads an argument of (an ignore attribute's Condition, a name
// attribute, an enum member name attribute, a root attribute) is crossed with every kind of argument a C# attribute can
// carry: none, a primitive, an enum value, a type, an array and a value that does not resolve. None may make the
// generator throw (Roslyn's TypedConstant.Value throws for an array), and each has a stated outcome.
public sealed partial class GeneratorTests
{
    public enum Expect
    {
        Omitted,
        Kept,
        KeptAndReported,
    }

    public static TheoryData<string, string, string, Expect> IgnoreCases => new()
    {
        { "none", "public int Condition { get; set; }", "", Expect.Omitted },
        { "primitive", "public int Condition { get; set; }", "(Condition = 3)", Expect.KeptAndReported },
        { "primitive null", "public string? Condition { get; set; }", "(Condition = null)", Expect.KeptAndReported },
        { "enum json.lite", "public Neemle.JsonLite.JsonLiteIgnoreCondition Condition { get; set; }", "(Condition = Neemle.JsonLite.JsonLiteIgnoreCondition.Never)", Expect.Kept },
        { "enum other", "public Kind Condition { get; set; }", "(Condition = Kind.Two)", Expect.KeptAndReported },
        { "type", "public System.Type? Condition { get; set; }", "(Condition = typeof(int))", Expect.KeptAndReported },
        { "array", "public int[]? Condition { get; set; }", "(Condition = new int[] { 1 })", Expect.KeptAndReported },
        { "array null", "public int[]? Condition { get; set; }", "(Condition = null)", Expect.KeptAndReported },
        { "error", "public System.Type? Condition { get; set; }", "(Condition = Missing.Value)", Expect.KeptAndReported },
        { "ctor enum json.lite", "public HideAttribute() { } public HideAttribute(Neemle.JsonLite.JsonLiteIgnoreCondition c) { }", "(Neemle.JsonLite.JsonLiteIgnoreCondition.Never)", Expect.Kept },
        { "ctor enum other", "public HideAttribute(Kind k) { }", "(Kind.Two)", Expect.KeptAndReported },
        { "ctor primitive", "public HideAttribute(int i) { }", "(1)", Expect.Omitted },
        { "ctor type", "public HideAttribute(System.Type t) { }", "(typeof(int))", Expect.Omitted },
        { "ctor array", "public HideAttribute(params int[] reasons) { }", "(1, 2)", Expect.Omitted },
        { "ctor error", "public HideAttribute(int i) { }", "(Missing.Value)", Expect.Omitted },
        // A named Condition that is present decides alone: it does not fall back to the constructor's Always.
        { "named array beside a ctor enum", "public HideAttribute(Neemle.JsonLite.JsonLiteIgnoreCondition c) { } public int[]? Condition { get; set; }",
            "(Neemle.JsonLite.JsonLiteIgnoreCondition.Always, Condition = new int[] { 1 })", Expect.KeptAndReported },
    };

    [Theory]
    [MemberData(nameof(IgnoreCases))]
    public void An_ignore_attribute_with_any_kind_of_argument_does_not_throw_and_has_its_stated_outcome(
        string argument, string declaration, string usage, Expect expected)
    {
        var run = Run($$"""
            [assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.Payload))]
            namespace App;

            public enum Kind { One, Two }

            [System.AttributeUsage(System.AttributeTargets.Property)]
            public sealed class HideAttribute : System.Attribute
            {
                {{declaration}}
            }

            public sealed class Payload
            {
                public int Sentinel { get; set; }
                [Hide{{usage}}] public int Value { get; set; }
            }
            """, Hide);

        Assert.True(run.Exception is null, argument + ": " + run.Exception);
        CodeText.Contains("WritePropertyName(\"sentinel\")", run.Text);
        var reported = run.Diagnostics.Count(d => d.Id == "JSONLITE004" && d.GetMessage().Contains("Condition = "));
        Assert.Equal(expected == Expect.KeptAndReported ? 1 : 0, reported);
        if (expected == Expect.Omitted) CodeText.DoesNotContain("WritePropertyName(\"value\")", run.Text);
        else CodeText.Contains("WritePropertyName(\"value\")", run.Text);
    }

    public static TheoryData<string, string, bool> NameCases => new()
    {
        { "none", "[Alias]", false },
        { "primitive string", "[Alias(\"custom\")]", true },
        { "primitive other", "[Alias(5)]", false },
        { "enum", "[Alias(Kind.Two)]", false },
        { "type", "[Alias(typeof(int))]", false },
        { "array", "[Alias(\"a\", \"b\")]", false },
        { "error", "[Alias(Missing.Value)]", false },
    };

    private const string AliasAttribute = """
        public enum Kind { One, Two }

        [System.AttributeUsage(System.AttributeTargets.Property | System.AttributeTargets.Field)]
        public sealed class AliasAttribute : System.Attribute
        {
            public AliasAttribute() { }
            public AliasAttribute(string name) { }
            public AliasAttribute(int number) { }
            public AliasAttribute(Kind kind) { }
            public AliasAttribute(System.Type type) { }
            public AliasAttribute(params string[] names) { }
        }
        """;

    [Theory]
    [MemberData(nameof(NameCases))]
    public void A_name_attribute_with_any_kind_of_argument_does_not_throw_and_renames_only_for_a_string(
        string argument, string usage, bool renames)
    {
        var run = Run($$"""
            [assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.Payload))]
            namespace App;

            {{AliasAttribute}}

            public sealed class Payload
            {
                {{usage}} public int Value { get; set; }
            }
            """, ("JsonLiteNameAttributes", "App.AliasAttribute"));

        Assert.True(run.Exception is null, argument + ": " + run.Exception);
        Assert.Empty(run.Diagnostics);
        CodeText.Contains(renames ? "WritePropertyName(\"custom\")" : "WritePropertyName(\"value\")", run.Text);
    }

    [Theory]
    [MemberData(nameof(NameCases))]
    public void An_enum_member_name_attribute_with_any_kind_of_argument_does_not_throw_and_renames_only_for_a_string(
        string argument, string usage, bool renames)
    {
        // EnumMemberNameAttributes is set through the emitter API (JsonLiteEmitOptions) only: there is no build property.
        var compilation = Compile($$"""
            namespace App;

            {{AliasAttribute}}

            public enum Level { {{usage}} Up, Down }

            public sealed class Payload { public Level Value { get; set; } }
            """);
        var options = new JsonLiteEmitOptions
        {
            EnumStyle = JsonLiteEnumStyle.String,
            EnumMemberNameAttributes = ImmutableArray.Create("App.AliasAttribute"),
        };
        string? text = null;
        var exception = Record.Exception(() =>
            text = JsonLiteEmitter.Render(JsonLiteEmitter.Plan(compilation, new[] { Type(compilation, "App.Payload") }, options), "App.Generated"));

        Assert.True(exception is null, argument + ": " + exception);
        CodeText.Contains(renames ? "WriteStringValue(\"custom\")" : "WriteStringValue(\"Up\")", text!);
        CodeText.Contains("WriteStringValue(\"Down\")", text!);
    }

    public static TheoryData<string, string, string[]> RootCases => new()
    {
        { "assembly: type", "[assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.Payload))]", new[] { "App.Payload" } },
        { "assembly: none", "[assembly: Neemle.JsonLite.JsonLiteRoot]", new string[0] },
        { "assembly: unresolved type", "[assembly: Neemle.JsonLite.JsonLiteRoot(typeof(Missing.Type))]", new string[0] },
    };

    [Theory]
    [MemberData(nameof(RootCases))]
    public void The_fixed_assembly_root_attribute_with_any_argument_does_not_throw_and_names_only_a_type(
        string argument, string attribute, string[] roots)
    {
        var source = attribute + """

            namespace App;
            public sealed class Payload { public int Value { get; set; } }
            """;
        var run = Run(source);
        Assert.True(run.Exception is null, argument + ": " + run.Exception);
        var found = JsonLiteRoots.Collect(Compile(source), Enumerable.Empty<string>()).Select(CodeText.Display);
        Assert.Equal(roots.Select(r => "global::" + r).Order(), found.Order());
    }

    public static TheoryData<string, string, string[]> TypeRootCases => new()
    {
        { "class: none", "[Neemle.JsonLite.JsonLiteRoot]", new[] { "App.Payload" } },
        { "class: type", "[Neemle.JsonLite.JsonLiteRoot(typeof(App.Other))]", new[] { "App.Other" } },
        { "class: unresolved type", "[Neemle.JsonLite.JsonLiteRoot(typeof(Missing.Type))]", new string[0] },
    };

    [Theory]
    [MemberData(nameof(TypeRootCases))]
    public void The_fixed_type_root_attribute_with_any_argument_does_not_throw_and_names_a_type(
        string argument, string attribute, string[] roots)
    {
        var source = $$"""
            namespace App;
            public sealed class Other { public int Value { get; set; } }
            {{attribute}}
            public sealed class Payload { public int Value { get; set; } }
            """;
        var run = Run(source);
        Assert.True(run.Exception is null, argument + ": " + run.Exception);
        var found = JsonLiteRoots.Collect(Compile(source), Enumerable.Empty<string>()).Select(CodeText.Display);
        Assert.Equal(roots.Select(r => "global::" + r).Order(), found.Order());
    }

    public static TheoryData<string, string> ConfiguredRootCases => new()
    {
        { "none", "[Stored]" },
        { "primitive", "[Stored(\"x\")]" },
        { "enum", "[Stored(Kind.Two)]" },
        { "type", "[Stored(typeof(int))]" },
        { "array", "[Stored(1, 2)]" },
        { "error", "[Stored(Missing.Value)]" },
    };

    [Theory]
    [MemberData(nameof(ConfiguredRootCases))]
    public void A_configured_root_attribute_is_matched_by_name_whatever_its_arguments(string argument, string usage)
    {
        // Carries reads no argument: a configured root attribute marks its type (or a member's type) as a root.
        var source = $$"""
            namespace App;
            public enum Kind { One, Two }
            public sealed class StoredAttribute : System.Attribute
            {
                public StoredAttribute() { }
                public StoredAttribute(string s) { }
                public StoredAttribute(Kind k) { }
                public StoredAttribute(System.Type t) { }
                public StoredAttribute(params int[] numbers) { }
            }
            {{usage}}
            public sealed class Payload { public int Value { get; set; } }
            """;
        var run = Run(source, ("JsonLiteRootAttributes", "App.StoredAttribute"));
        Assert.True(run.Exception is null, argument + ": " + run.Exception);
        var roots = JsonLiteRoots.Collect(Compile(source), new[] { "App.StoredAttribute" }).Select(CodeText.Display).ToArray();
        Assert.Equal(new[] { "global::App.Payload" }, roots);
    }

    // The invariant is the compiler's: src/Emit bans TypedConstant.Value and .Values (RS0030, an error under
    // TreatWarningsAsErrors) and reads an argument only through AttributeArguments.TryRead, whose one suppression is the
    // only access. This guards the CONFIGURATION TEXT (the package, the ban file, no other suppression or severity change),
    // so a runtime matrix that stays green cannot hide a dropped ban; that the analyzer runs and fails a build is shown by
    // building a forbidden read, not by this test.
    [Fact]
    public void The_banned_api_analyzer_is_wired_and_TryRead_holds_the_only_suppressed_access()
    {
        var emit = Path.GetFullPath(Path.Combine(ProjectDirectory(), "..", "..", "src", "Emit"));
        var project = File.ReadAllText(Path.Combine(emit, "Emit.csproj"));
        Assert.Contains("Microsoft.CodeAnalysis.BannedApiAnalyzers", project);
        Assert.Matches(@"<AdditionalFiles Include=""BannedSymbols\.txt""\s*/>", project);
        var banned = File.ReadAllText(Path.Combine(emit, "BannedSymbols.txt"));
        Assert.Contains("P:Microsoft.CodeAnalysis.TypedConstant.Value;", banned);
        Assert.Contains("P:Microsoft.CodeAnalysis.TypedConstant.Values;", banned);

        // Only the repository's own configuration files, by name: a package cache can live inside the working directory (CI
        // sets NUGET_PACKAGES there) and ships .editorconfig and .globalconfig files of its own, which are not ours.
        var root = Path.GetFullPath(Path.Combine(emit, "..", ".."));
        var configurations = new[]
        {
            "Directory.Build.props", Path.Combine("src", "Directory.Build.props"), Path.Combine("src", "Emit", "Emit.csproj"),
            ".editorconfig", ".globalconfig", Path.Combine("src", ".editorconfig"), Path.Combine("src", ".globalconfig"),
            Path.Combine("src", "Emit", ".editorconfig"), Path.Combine("src", "Emit", ".globalconfig"),
        };
        Assert.All(configurations.Select(name => Path.Combine(root, name)).Where(File.Exists),
            path => Assert.DoesNotContain("RS0030", File.ReadAllText(path)));

        var suppressions = Directory.GetFiles(emit, "*.cs", SearchOption.AllDirectories)
            .Where(path => Path.GetRelativePath(emit, path).Split(Path.DirectorySeparatorChar)[0] is not ("bin" or "obj"))
            .SelectMany(path => Regex.Matches(File.ReadAllText(path), @"#pragma\s+warning\s+disable[^\r\n]*RS0030").Select(_ => Path.GetFileName(path)))
            .ToArray();
        // Adapted by JSON-4: the two in Admission.cs are Planner.Admit (the one call of Sized.Create and the formatting of an admitted type) and Planner.Brief (the name of a rejected type).
        Assert.Equal(new[] { "Admission.cs", "Admission.cs", "AttributeArguments.cs" }, suppressions.OrderBy(name => name, StringComparer.Ordinal));
    }
}
