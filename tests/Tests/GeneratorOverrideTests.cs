using Xunit;

namespace Neemle.JsonLite.Tests;

// JSON-2: the planner reads the ignore attribute of an override, not only that of the virtual member it overrides.
public sealed partial class GeneratorTests
{
    private const string WireIgnore = """
        namespace App;
        [System.AttributeUsage(System.AttributeTargets.Property)] public sealed class WireIgnoreAttribute : System.Attribute { }
        public class Base { public virtual string Secret { get; set; } = ""; }
        """;

    private static string OverrideCodec(string root, string declarations)
    {
        var run = Run($"[assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.{root}))]\n{WireIgnore}\n{declarations}",
            ("JsonLiteIgnoreAttributes", "App.WireIgnoreAttribute"));
        Assert.Empty(run.Diagnostics);
        var problems = run.Output.GetDiagnostics().Where(d => d.Severity >= Microsoft.CodeAnalysis.DiagnosticSeverity.Warning).ToList();
        Assert.True(problems.Count == 0, string.Join("\n", problems) + "\n" + run.Text);
        return run.Text;
    }

    [Theory]
    // The reported shape: the attribute on the override, none on the virtual base member.
    [InlineData("Reply", "public sealed class Reply : Base { public int Count { get; set; } = 1; [WireIgnore] public override string Secret { get; set; } = \"t\"; }")]
    // Any override of a chain may carry it: the most derived, or one in the middle that a plain override sits above.
    [InlineData("Deep", "public class Middle : Base { public override string Secret { get; set; } = \"m\"; } public sealed class Deep : Middle { public int N { get; set; } [WireIgnore] public override string Secret { get; set; } = \"d\"; }")]
    [InlineData("Leaf", "public class Middle : Base { [WireIgnore] public override string Secret { get; set; } = \"m\"; } public sealed class Leaf : Middle { public int N { get; set; } public override string Secret { get; set; } = \"l\"; }")]
    public void An_ignore_attribute_on_an_override_keeps_the_member_out_of_the_codec_whatever_the_base_declares(string root, string declarations)
    {
        var text = OverrideCodec(root, declarations);
        CodeText.DoesNotContain("WritePropertyName(\"secret\")", text);
        CodeText.DoesNotContain(".Secret", text);
        Assert.Contains(root == "Reply" ? "\"count\"" : "\"n\"", text);
    }

    [Fact]
    public void An_override_without_the_attribute_still_writes_the_member()
    {
        var text = OverrideCodec("Plain", "public sealed class Plain : Base { public override string Secret { get; set; } = \"p\"; }");
        CodeText.Contains("WritePropertyName(\"secret\")", text);
    }

    [Fact]
    public void A_member_that_hides_an_ignored_override_is_written_and_the_hidden_override_adds_nothing()
    {
        var text = OverrideCodec("Hider", "public class Middle : Base { [WireIgnore] public override string Secret { get; set; } = \"m\"; } public sealed class Hider : Middle { public new string Secret { get; set; } = \"h\"; }");
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(text, "WritePropertyName\\(\"secret\"\\)"));
    }

    // An ignored slot keeps its JSON name and sits where its root declaration is; the root of an override is the virtual member
    // in the base type, which comes after every member of the derived type, so a derived member that reuses the name is written
    // where it is declared and is the only one written under it.
    [Fact]
    public void A_member_that_reuses_the_name_of_an_ignored_override_is_written_where_it_is_declared()
    {
        var text = OverrideCodec("Slotted", "public sealed class Slotted : Base { public int Count { get; set; } [WireIgnore] public override string Secret { get; set; } = \"s\"; public int Last { get; set; } [System.Text.Json.Serialization.JsonPropertyName(\"secret\")] public int Token { get; set; } }");
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(text, "WritePropertyName\\(\"secret\"\\)"));
        Assert.True(text.IndexOf("WritePropertyName(\"last\")", StringComparison.Ordinal) < text.IndexOf("WritePropertyName(\"secret\")", StringComparison.Ordinal), text);
        CodeText.DoesNotContain(".Secret", text);
    }

    // A required member that is left out of the codec is still required of the object initializer: the generated code
    // must compile, and read nothing for it.
    [Theory]
    [InlineData("[System.Text.Json.Serialization.JsonIgnore] public required string S { get; set; } public int N { get; set; }")]
    [InlineData("[System.Text.Json.Serialization.JsonIgnore] public required int S { get; set; } public int N { get; set; }")]
    public void An_ignored_required_member_is_initialised_to_its_default_so_the_codec_compiles(string members)
    {
        var run = Run("[assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.R))]\nnamespace App; public sealed class R { " + members + " }");
        Assert.Empty(run.Diagnostics);
        var errors = run.Output.GetDiagnostics().Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error).ToList();
        Assert.True(errors.Count == 0, string.Join("\n", errors) + "\n" + run.Text);
        CodeText.Contains("S = default!", run.Text);
        CodeText.DoesNotContain("WritePropertyName(\"s\")", run.Text);
    }

    // The argument for a constructor parameter bound to an ignored member is typed, so it still selects the chosen overload.
    [Theory]
    [InlineData("int", "string")]
    [InlineData("string?", "int")]
    [InlineData("int?", "string")]
    public void A_constructor_argument_for_an_ignored_member_is_typed_so_overloads_stay_unambiguous(string type, string other)
    {
        var run = Run("[assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.R))]\nnamespace App; public sealed class R { [Neemle.JsonLite.JsonLiteConstructor] public R(" + type + " s) { S = s; } public R(" + other + " other) { } "
            + "[System.Text.Json.Serialization.JsonIgnore] public " + type + " S { get; set; } }");
        Assert.Empty(run.Diagnostics);
        var errors = run.Output.GetDiagnostics().Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error).ToList();
        Assert.True(errors.Count == 0, string.Join("\n", errors) + "\n" + run.Text);
    }

    // An explicit null (or default) for the parameter of an ignored member is typed as well.
    [Theory]
    [InlineData("string?", "= null")]
    [InlineData("int?", "= null")]
    [InlineData("Pt", "= default")]
    public void An_explicit_null_or_default_for_an_ignored_members_parameter_is_typed(string type, string initial)
    {
        var run = Run("[assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.R))]\nnamespace App; public struct Pt { public int X { get; set; } } public sealed class R { [Neemle.JsonLite.JsonLiteConstructor] public R(" + type + " s " + initial + ") { S = s; } public R(long other) { } "
            + "[Neemle.JsonLite.JsonLiteIgnore] public " + type + " S { get; set; } }");
        Assert.Empty(run.Diagnostics);
        var errors = run.Output.GetDiagnostics().Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error).ToList();
        Assert.True(errors.Count == 0, string.Join("\n", errors) + "\n" + run.Text);
    }

    // The slot policy over a chain of three declarations: the most derived one that carries an ignore attribute decides.
    [Theory]
    [InlineData("[WireIgnore]", "", "", true)]
    [InlineData("", "[WireIgnore]", "", true)]
    [InlineData("", "", "[WireIgnore]", true)]
    [InlineData("[WireIgnore]", "[Neemle.JsonLite.JsonLiteIgnore(Neemle.JsonLite.JsonLiteIgnoreCondition.Never)]", "", false)]
    [InlineData("[WireIgnore]", "[Neemle.JsonLite.JsonLiteIgnore(Neemle.JsonLite.JsonLiteIgnoreCondition.Never)]", "[WireIgnore]", true)]
    [InlineData("", "[WireIgnore]", "[Neemle.JsonLite.JsonLiteIgnore(Neemle.JsonLite.JsonLiteIgnoreCondition.Never)]", false)]
    [InlineData("[Neemle.JsonLite.JsonLiteIgnore(Neemle.JsonLite.JsonLiteIgnoreCondition.WhenWritingNull)]", "[WireIgnore]", "", true)]
    public void The_most_derived_declaration_that_carries_an_ignore_attribute_decides(string root, string middle, string leaf, bool left)
    {
        var run = Run("[assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.Leaf))]\nnamespace App;\n"
            + "[System.AttributeUsage(System.AttributeTargets.Property)] public sealed class WireIgnoreAttribute : System.Attribute { }\n"
            + "public class Top { " + root + " public virtual string Secret { get; set; } = \"t\"; }\n"
            + "public class Mid : Top { " + middle + " public override string Secret { get; set; } = \"m\"; }\n"
            + "public sealed class Leaf : Mid { public int N { get; set; } " + leaf + " public override string Secret { get; set; } = \"l\"; }",
            ("JsonLiteIgnoreAttributes", "App.WireIgnoreAttribute"));
        Assert.Null(run.Exception);
        Assert.Empty(run.Diagnostics);
        Assert.True(run.Output.GetDiagnostics().All(d => d.Severity != Microsoft.CodeAnalysis.DiagnosticSeverity.Error), Errors(run));
        var text = run.Text;
        if (left) CodeText.DoesNotContain("WritePropertyName(\"secret\")", text);
        else CodeText.Contains("WritePropertyName(\"secret\")", text);
    }
}
