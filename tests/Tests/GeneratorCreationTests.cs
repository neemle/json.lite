using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace Neemle.JsonLite.Tests;

// How the generated reader creates an object (JSON-2): every constructor argument is a local of the parameter's own type
// passed by name, so the call binds to the chosen constructor and to no other overload; the object initializer is computed
// from the type, so a required member that is ignored or not serialized is still set.
public sealed partial class GeneratorTests
{
    // The constructor the first object creation of the named type in the generated code binds to; null when it binds to none.
    private static IMethodSymbol? BoundConstructor(RunResult run, string typeName)
    {
        var tree = run.Output.SyntaxTrees.Skip(1).First();
        var model = run.Output.GetSemanticModel(tree);
        var type = run.Output.GetTypeByMetadataName(typeName)!;
        foreach (var creation in tree.GetRoot().DescendantNodes().OfType<BaseObjectCreationExpressionSyntax>())
            if (model.GetSymbolInfo(creation).Symbol is IMethodSymbol bound && SymbolEqualityComparer.Default.Equals(bound.ContainingType, type))
                return bound;
        return null;
    }

    private static string Errors(RunResult run) =>
        string.Join("\n", run.Output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error)) + "\n" + run.Text;

    [Theory]
    [InlineData("int", "5", "[System.Text.Json.Serialization.JsonIgnore]")]
    [InlineData("bool", "true", "[System.Text.Json.Serialization.JsonIgnore]")]
    [InlineData("int", "5", "[Neemle.JsonLite.JsonLiteIgnore]")]
    public void An_ignored_nullable_parameter_with_a_default_binds_to_the_marked_constructor_not_to_an_overload(string type, string value, string ignore)
    {
        var run = Run("[assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.C))]\nnamespace App; public sealed class C { "
            + $"[Neemle.JsonLite.JsonLiteConstructor] public C({type}? secret = {value}) {{ Secret = secret; }} "
            + $"public C({type} secret) {{ Secret = secret; }} "
            + $"{ignore} public {type}? Secret {{ get; set; }} public int N {{ get; set; }} }}");
        Assert.Null(run.Exception);
        Assert.Empty(run.Diagnostics);
        Assert.True(run.Output.GetDiagnostics().All(d => d.Severity != DiagnosticSeverity.Error), Errors(run));
        var chosen = run.Output.GetTypeByMetadataName("App.C")!.InstanceConstructors
            .Single(c => c.Parameters.Length == 1 && c.Parameters[0].Type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T);
        Assert.True(SymbolEqualityComparer.Default.Equals(chosen, BoundConstructor(run, "App.C")), run.Text);
    }

    [Theory]
    [InlineData("ref int p")]
    [InlineData("in int p")]
    [InlineData("out int p")]
    public void A_by_reference_constructor_parameter_is_reported(string parameter)
    {
        var body = parameter.StartsWith("out", StringComparison.Ordinal) ? "p = 0;" : "";
        var run = Run("[assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.C))]\nnamespace App; public sealed class C { "
            + $"[Neemle.JsonLite.JsonLiteConstructor] public C({parameter}) {{ {body} }} public int N {{ get; set; }} }}");
        Assert.Null(run.Exception);
        Assert.Contains(run.Diagnostics, d => d.Id == "JSONLITE003" && d.GetMessage().Contains("passed by reference"));
    }

    [Theory]
    [InlineData("[System.Text.Json.Serialization.JsonIgnore] public required string S { get; set; }", "S = default!")]
    [InlineData("[System.Text.Json.Serialization.JsonIgnore] public required int S { get; init; }", "S = default!")]
    [InlineData("public required int F;", "F = default!")]
    [InlineData("public required int S { get; set; }", "S = m0")]
    public void A_required_member_is_set_in_the_initializer_whether_or_not_it_is_serialized(string member, string assignment)
    {
        var run = Run("[assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.C))]\nnamespace App; public sealed class C { " + member + " public int N { get; set; } }");
        Assert.Null(run.Exception);
        Assert.Empty(run.Diagnostics);
        Assert.True(run.Output.GetDiagnostics().All(d => d.Severity != DiagnosticSeverity.Error), Errors(run));
        CodeText.Contains(assignment, run.Text);
    }

    [Fact]
    public void An_internal_required_member_of_an_internal_type_is_set_too()
    {
        var run = Run("[assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.C))]\nnamespace App; internal sealed class C { internal required int F; internal required int S { get; set; } public int N { get; set; } }");
        Assert.Null(run.Exception);
        Assert.Empty(run.Diagnostics);
        Assert.True(run.Output.GetDiagnostics().All(d => d.Severity != DiagnosticSeverity.Error), Errors(run));
        CodeText.Contains("F = default!", run.Text);
        CodeText.Contains("S = default!", run.Text);
    }

    [Fact]
    public void A_required_member_of_a_base_type_is_set_too()
    {
        var run = Run("[assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.C))]\nnamespace App; public class Base { public required int F; public virtual required int V { get; set; } } "
            + "public sealed class C : Base { public override required int V { get; set; } public int N { get; set; } }");
        Assert.Null(run.Exception);
        Assert.True(run.Output.GetDiagnostics().All(d => d.Severity != DiagnosticSeverity.Error), Errors(run));
        CodeText.Contains("F = default!", run.Text);
        CodeText.Contains("V = m", run.Text);
    }

    [Fact]
    public void A_constructor_that_sets_the_required_members_leaves_them_to_the_constructor()
    {
        var run = Run("[assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.C))]\nnamespace App; public sealed class C { "
            + "[System.Diagnostics.CodeAnalysis.SetsRequiredMembers] public C() { S = \"c\"; F = 1; } public required string S { get; set; } public required int F; public int N { get; set; } }");
        Assert.Null(run.Exception);
        Assert.Empty(run.Diagnostics);
        Assert.True(run.Output.GetDiagnostics().All(d => d.Severity != DiagnosticSeverity.Error), Errors(run));
        CodeText.Contains("var result = new global::App.C();", run.Text);
        // The settable required member is assigned afterwards, and only when the input has it.
        CodeText.Contains("result.S = m0", run.Text);
    }

    [Fact]
    public void An_argument_for_a_constructor_parameter_that_is_read_is_a_local_of_the_parameters_type()
    {
        var run = Run("[assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.C))]\nnamespace App; public sealed class C { "
            + "[Neemle.JsonLite.JsonLiteConstructor] public C(int? n = 3, string s = \"x\", long skipped = 7) { N = n; S = s; Skipped = skipped; } "
            + "public C(long other) { } public int? N { get; } public string S { get; } [System.Text.Json.Serialization.JsonIgnore] public long Skipped { get; } }");
        Assert.Null(run.Exception);
        Assert.Empty(run.Diagnostics);
        Assert.True(run.Output.GetDiagnostics().All(d => d.Severity != DiagnosticSeverity.Error), Errors(run));
        CodeText.Contains("int? a0 = m0;", run.Text);
        CodeText.Contains("string a1 = m1;", run.Text);
        CodeText.Contains("long a2 = (long)(7);", run.Text);
        CodeText.Contains("new global::App.C(a0, a1, a2)", run.Text);
    }

    [Theory]
    [InlineData("public unsafe C(int* p) { }", "int*")]
    [InlineData("public unsafe C(delegate*<int> p) { }", "delegate*<int>")]
    [InlineData("public C(R p) { }", "R")]
    public void A_constructor_parameter_a_local_cannot_hold_is_reported(string constructor, string display)
    {
        var run = Run("[assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.C))]\nnamespace App; public ref struct R { } public sealed unsafe class C { [Neemle.JsonLite.JsonLiteConstructor] "
            + constructor + " [Neemle.JsonLite.JsonLiteIgnore] public int P { get; set; } public int N { get; set; } }");
        Assert.Null(run.Exception);
        Assert.Contains(run.Diagnostics, d => d.Id == "JSONLITE003" && d.GetMessage().Contains("cannot hold") && d.GetMessage().Contains(display));
    }

    [Fact]
    public void Two_constructor_parameters_that_bind_to_one_property_are_reported()
    {
        var run = Run("[assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.C))]\nnamespace App; public sealed class C { "
            + "[Neemle.JsonLite.JsonLiteConstructor] public C(int p = 1, int P = 2) { this.P = p + P; } public int P { get; } }");
        Assert.Null(run.Exception);
        Assert.Contains(run.Diagnostics, d => d.Id == "JSONLITE003" && d.GetMessage().Contains("more than one constructor parameter binds to the property 'P'"));
    }

    [Fact]
    public void A_parameter_binds_to_the_slot_of_its_exact_name_before_one_that_differs_in_case()
    {
        var run = Run("[assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.C))]\nnamespace App; public sealed class C { "
            + "[Neemle.JsonLite.JsonLiteConstructor] public C(int Secret, int other) { this.Secret = Secret; this.other = other; } "
            + "[Neemle.JsonLite.JsonLiteIgnore] public int Secret { get; } public int other { get; } [System.Text.Json.Serialization.JsonPropertyName(\"s\")] public int secret { get; set; } }");
        Assert.Null(run.Exception);
        Assert.Empty(run.Diagnostics);
        Assert.True(run.Output.GetDiagnostics().All(d => d.Severity != DiagnosticSeverity.Error), Errors(run));
        // Secret is the ignored slot, so its argument is a default; other is read; the live secret is not a constructor argument.
        CodeText.Contains("int a0 = default(int)!;", run.Text);
        CodeText.Contains("int a1 = m0;", run.Text);
        CodeText.Contains("result.secret = m1", run.Text);
    }

    [Fact]
    public void A_parameter_that_matches_several_properties_differing_only_in_case_is_reported()
    {
        var run = Run("[assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.C))]\nnamespace App; public sealed class C { "
            + "[Neemle.JsonLite.JsonLiteConstructor] public C(int SECRET) { } "
            + "[Neemle.JsonLite.JsonLiteIgnore] public int Secret { get; } [System.Text.Json.Serialization.JsonPropertyName(\"s\")] public int secret { get; set; } }");
        Assert.Null(run.Exception);
        Assert.Contains(run.Diagnostics, d => d.Id == "JSONLITE003" && d.GetMessage().Contains("differ only in case (Secret, secret)"));
    }

    [Fact]
    public void A_parameter_of_a_property_whose_type_is_not_supported_matches_no_serialized_property()
    {
        var run = Run("[assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.C))]\nnamespace App; public sealed class C { "
            + "[Neemle.JsonLite.JsonLiteConstructor] public C(object x) { X = x; } public object X { get; } public int N { get; set; } }");
        Assert.Null(run.Exception);
        Assert.Contains(run.Diagnostics, d => d.Id == "JSONLITE001");
        Assert.Contains(run.Diagnostics, d => d.Id == "JSONLITE003" && d.GetMessage().Contains("matches no serialized property"));
    }

    // A member of a more derived type that the generated code reaches by the same name takes the property's place, so the
    // property is out of reach and not serialized; one the generated code cannot reach hides nothing.
    [Theory]
    [InlineData("public new string P = \"f\";", false)]
    [InlineData("internal new string P => \"i\";", false)]
    [InlineData("public new string P() => \"m\";", false)]
    [InlineData("public new class P { }", false)]
    [InlineData("private new string P = \"x\";", true)]
    [InlineData("protected new string P = \"x\";", true)]
    public void A_property_hidden_by_a_member_the_generated_code_reaches_is_not_serialized(string hider, bool stillSerialized)
    {
        var run = Run("[assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.Leaf))]\nnamespace App; public class Base { public int P { get; set; } public int B { get; set; } } "
            + "public class Middle : Base { } public sealed class Leaf : Middle { " + hider + " public int N { get; set; } }");
        Assert.Null(run.Exception);
        Assert.Empty(run.Diagnostics);
        Assert.True(run.Output.GetDiagnostics().All(d => d.Severity != DiagnosticSeverity.Error), Errors(run));
        if (stillSerialized) CodeText.Contains("WritePropertyName(\"p\")", run.Text);
        else CodeText.DoesNotContain("WritePropertyName(\"p\")", run.Text);
        CodeText.Contains("WritePropertyName(\"b\")", run.Text);
    }
}
