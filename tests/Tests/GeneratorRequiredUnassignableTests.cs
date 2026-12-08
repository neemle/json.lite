using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Neemle.JsonLite.Emit;
using Xunit;

namespace Neemle.JsonLite.Tests;

// JSON-9: a required marker on a member that nothing can assign (no setter or init accessor that json.lite can reach, and no
// constructor parameter that binds it) was planned as required, and the reader then tested a "seen" local that was never
// declared (CS0103). It is JSONLITE009 now. Only declarations of the root type are pinned here; an override that carries the
// marker follows the slot policy of JSON-5.
public sealed partial class GeneratorTests
{
    private const string Refusal = " is required but json.lite cannot assign it: it has no public setter or init accessor and no constructor parameter binds it";

    private static RunResult RunRoot(string declaration, string type = "C") =>
        Run($"[assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.{type}))]\nnamespace App;\n" + declaration);

    private static void Refused(RunResult run, params string[] members) => RefusedIn(run, "C", members);

    // The members are named as the message names them: the display of the type that is planned, a dot, the member.
    private static void RefusedIn(RunResult run, string type, params string[] members) =>
        RefusedAs(run, members.Select(m => $"{type}.{m}").ToArray());

    // The names are as the message names them, after the namespace: the display of the type that is planned, a dot, the member.
    private static void RefusedAs(RunResult run, params string[] names)
    {
        NoException(run);
        var reported = run.Diagnostics.Where(d => d.Id == "JSONLITE009").Select(d => d.GetMessage()).ToList();
        Assert.Equal(names.Select(n => $"'global::App.{n}'" + Refusal).Order(StringComparer.Ordinal), reported.Order(StringComparer.Ordinal));
        Assert.All(run.Diagnostics, d => Assert.Equal(DiagnosticSeverity.Error, d.Severity));
        Assert.Equal(names.Length, run.Diagnostics.Length);
        // The error stops the build, and the codec that is still written compiles: no CS0103 follows it.
        Assert.True(run.Output.GetDiagnostics().All(d => d.Severity != DiagnosticSeverity.Error), Errors(run));
    }

    private static void Accepted(RunResult run)
    {
        NoException(run);
        Assert.Empty(run.Diagnostics);
        Assert.True(run.Output.GetDiagnostics().All(d => d.Severity != DiagnosticSeverity.Error), Errors(run));
    }

    [Theory]
    [InlineData("[Neemle.JsonLite.JsonLiteRequired] public int X { get; }")]
    [InlineData("[System.Text.Json.Serialization.JsonRequired] public int X { get; }")]
    [InlineData("[Neemle.JsonLite.JsonLiteRequired] public int X => 1;")]
    [InlineData("[System.Text.Json.Serialization.JsonRequired] public int X => 1;")]
    [InlineData("[Neemle.JsonLite.JsonLiteRequired] public int X { get; } = 5;")]
    [InlineData("[Neemle.JsonLite.JsonLiteRequired] public int X { get; private set; }")]
    [InlineData("[System.Text.Json.Serialization.JsonRequired] public int X { get; protected set; }")]
    [InlineData("[Neemle.JsonLite.JsonLiteRequired] public int X { get; internal set; }")]
    [InlineData("[Neemle.JsonLite.JsonLiteRequired] public int X { get; private init; }")]
    [InlineData("[Neemle.JsonLite.JsonLiteRequired] public string X { get; } = \"\";")]
    [InlineData("[Neemle.JsonLite.JsonLiteRequired] public System.Collections.Generic.List<int> X { get; } = new();")]
    public void A_required_marker_on_a_member_with_no_public_setter_and_no_binding_parameter_is_reported(string member)
    {
        var run = RunRoot("public sealed class C { " + member + " public int N { get; set; } }");

        Refused(run, "X");
        // The member that is fine keeps its codec, and the refused one is still written.
        CodeText.Contains("WritePropertyName(\"n\")", run.Text);
        CodeText.Contains("WritePropertyName(\"x\")", run.Text);
        CodeText.DoesNotContain("MissingRequired(\"App.C\", \"x\")", run.Text);
    }

    [Fact]
    public void The_report_names_the_offending_member_only_and_the_other_members_keep_their_codec()
    {
        var run = RunRoot("""
            public sealed class C
            {
                [Neemle.JsonLite.JsonLiteRequired] public int Fine { get; set; }
                [Neemle.JsonLite.JsonLiteRequired] public int Created { get; init; }
                [Neemle.JsonLite.JsonLiteRequired] public int Bad { get; }
                public int Plain { get; }
                public int Free { get; set; }
            }
            """);

        Refused(run, "Bad");
        CodeText.Contains("MissingRequired(\"App.C\", \"fine\")", run.Text);
        CodeText.Contains("MissingRequired(\"App.C\", \"created\")", run.Text);
        CodeText.DoesNotContain("MissingRequired(\"App.C\", \"bad\")", run.Text);
        CodeText.DoesNotContain("MissingRequired(\"App.C\", \"plain\")", run.Text);
        CodeText.Contains("WritePropertyName(\"plain\")", run.Text);
    }

    [Fact]
    public void Each_member_nothing_can_assign_is_reported_once()
    {
        var run = RunRoot("""
            public sealed class C
            {
                [Neemle.JsonLite.JsonLiteRequired] public int A { get; }
                [System.Text.Json.Serialization.JsonRequired] public int B => 2;
                [Neemle.JsonLite.JsonLiteRequired, System.Text.Json.Serialization.JsonRequired] public int D { get; private set; }
                public int Free { get; set; }
            }
            """);

        Refused(run, "A", "B", "D");
    }

    [Fact]
    public void The_marker_in_both_spellings_on_one_member_is_one_report()
    {
        var run = RunRoot("public sealed class C { [Neemle.JsonLite.JsonLiteRequired, System.Text.Json.Serialization.JsonRequired] public int X { get; } }");

        Refused(run, "X");
    }

    [Fact]
    public void A_get_only_required_member_of_a_record_is_reported_once()
    {
        var run = RunRoot("public sealed record C(int N) { [Neemle.JsonLite.JsonLiteRequired] public int X { get; } }");

        Refused(run, "X");
    }

    [Fact]
    public void A_get_only_required_member_inherited_from_a_base_type_is_reported_on_the_type_that_is_planned()
    {
        var run = RunRoot("public class B { [Neemle.JsonLite.JsonLiteRequired] public int X { get; } } public sealed class C : B { public int N { get; set; } }");

        Refused(run, "X");
    }

    [Fact]
    public void A_get_only_required_member_of_a_struct_is_reported()
    {
        var run = RunRoot("public struct C { [Neemle.JsonLite.JsonLiteRequired] public int X { get; } public int N { get; set; } }");

        Refused(run, "X");
    }

    [Fact]
    public void A_type_that_reaches_the_member_through_another_type_reports_it_with_the_type_that_declares_it()
    {
        var run = RunRoot("public sealed class Outer { public C? Inner { get; set; } } public sealed class C { [Neemle.JsonLite.JsonLiteRequired] public int X { get; } }", "Outer");

        Refused(run, "X");
    }

    // The C# required modifier on a public property whose setter is not public: the compiler asks for it, json.lite cannot assign it.
    [Fact]
    public void The_required_modifier_on_a_property_whose_setter_is_not_public_is_reported()
    {
        var run = RunRoot("internal sealed class C { public required int X { get; internal set; } public int N { get; set; } }");

        Refused(run, "X");
        // The object initializer still sets it, as it does for a required member that is not serialized.
        CodeText.Contains("X = default!", run.Text);
    }

    [Fact]
    public void The_required_modifier_on_an_internal_property_is_not_a_member_and_is_set_to_its_default()
    {
        var run = RunRoot("internal sealed class C { internal required int X { get; set; } public int N { get; set; } }");

        Accepted(run);
        CodeText.Contains("X = default!", run.Text);
    }

    [Theory]
    [InlineData("[Neemle.JsonLite.JsonLiteRequired] public int X { get; set; }")]
    [InlineData("[System.Text.Json.Serialization.JsonRequired] public int X { get; set; }")]
    [InlineData("[Neemle.JsonLite.JsonLiteRequired] public int X { get; init; }")]
    [InlineData("[System.Text.Json.Serialization.JsonRequired] public int X { get; init; }")]
    [InlineData("public required int X { get; set; }")]
    [InlineData("public required int X { get; init; }")]
    public void A_required_member_with_a_setter_or_an_init_accessor_is_planned_as_before(string member)
    {
        var run = RunRoot("public sealed class C { " + member + " public int N { get; set; } }");

        Accepted(run);
        if (!member.Contains("required int"))
            CodeText.Contains("MissingRequired(\"App.C\", \"x\")", run.Text);
    }

    [Theory]
    [InlineData("Neemle.JsonLite.JsonLiteRequired")]
    [InlineData("System.Text.Json.Serialization.JsonRequired")]
    public void A_get_only_member_that_a_constructor_parameter_binds_may_be_required(string marker)
    {
        var run = RunRoot($"public sealed class C {{ public C(int x) {{ X = x; }} [{marker}] public int X {{ get; }} }}");

        Accepted(run);
        CodeText.Contains("MissingRequired(\"App.C\", \"x\")", run.Text);
    }

    [Theory]
    [InlineData("[Neemle.JsonLite.JsonLiteConstructor] public C(int x, int y = 0) { X = x; Y = y; }")]
    [InlineData("public C(int X) { this.X = X; }")]
    public void A_get_only_required_member_bound_by_a_constructor_is_refused_when_missing_and_read_when_present(string constructor)
    {
        var run = RunRoot("public sealed class C { " + constructor
            + " [Neemle.JsonLite.JsonLiteRequired] public int X { get; } public int Y { get; } }");

        Accepted(run);
        var (present, missing) = ReadBack(run, "App.C", "x", "{\"x\":7}", "{\"y\":1}");

        Assert.Equal(7, present);
        Assert.Contains("x", missing);
    }

    // Loads the emitted codec of a type and reads two inputs: the value of the property read from the first, and the message
    // of the JsonLiteException the second is refused with.
    private static (object? Present, string Missing) ReadBack(RunResult run, string typeName, string property, string present, string missing)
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
            var read = typeof(JsonCodec).GetMethod("Read")!.MakeGenericMethod(type);
            var value = type.GetProperty(property, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase)!
                .GetValue(read.Invoke(null, new object[] { present }));
            var thrown = Assert.Throws<TargetInvocationException>(() => read.Invoke(null, new object[] { missing }));
            return (value, Assert.IsType<JsonLiteException>(thrown.InnerException).Message);
        }
        finally
        {
            context.Unload();
        }
    }

    [Fact]
    public void A_record_primary_constructor_parameter_binds_a_required_marker_on_its_property()
    {
        var run = RunRoot("public sealed record C([property: Neemle.JsonLite.JsonLiteRequired] int X);");

        Accepted(run);
        CodeText.Contains("MissingRequired(\"App.C\", \"x\")", run.Text);
    }

    [Fact]
    public void A_constructor_parameter_that_differs_from_the_member_only_in_case_binds_it()
    {
        var run = RunRoot("public sealed class C { public C(int x) { X = x; } [Neemle.JsonLite.JsonLiteRequired] public int X { get; } }");

        Accepted(run);
    }

    [Theory]
    [InlineData("public int X { get; }")]
    [InlineData("public int X => 1;")]
    [InlineData("public int X { get; private set; }")]
    public void An_unmarked_member_nothing_can_assign_is_written_and_not_read_with_no_diagnostic(string member)
    {
        var run = RunRoot("public sealed class C { " + member + " public int N { get; set; } }");

        Accepted(run);
        CodeText.Contains("WritePropertyName(\"x\")", run.Text);
        CodeText.DoesNotContain("MissingRequired(\"App.C\", \"x\")", run.Text);
    }

    [Theory]
    [InlineData("[Neemle.JsonLite.JsonLiteRequired, System.Text.Json.Serialization.JsonIgnore] public int X { get; }")]
    [InlineData("[System.Text.Json.Serialization.JsonRequired, Neemle.JsonLite.JsonLiteIgnore] public int X { get; }")]
    [InlineData("[Neemle.JsonLite.JsonLiteRequired, Neemle.JsonLite.JsonLiteIgnore] public int X => 1;")]
    [InlineData("[System.Text.Json.Serialization.JsonRequired, System.Text.Json.Serialization.JsonIgnore] public int X => 1;")]
    public void A_get_only_member_that_is_both_required_and_ignored_is_not_a_member_and_stays_silent(string member)
    {
        var run = RunRoot("public sealed class C { " + member + " public int N { get; set; } }");

        Accepted(run);
        CodeText.DoesNotContain("WritePropertyName(\"x\")", run.Text);
        CodeText.DoesNotContain("MissingRequired(\"App.C\", \"x\")", run.Text);
    }

    [Fact]
    public void A_constructor_that_sets_the_required_members_does_not_make_a_get_only_required_marker_assignable()
    {
        var run = RunRoot("public sealed class C { [System.Diagnostics.CodeAnalysis.SetsRequiredMembers] public C() { } "
            + "public required int R { get; set; } [Neemle.JsonLite.JsonLiteRequired] public int X { get; } }");

        Refused(run, "X");
    }

    [Fact]
    public void A_constructor_that_sets_the_required_members_still_binds_a_required_marker_by_parameter()
    {
        var run = RunRoot("public sealed class C { [System.Diagnostics.CodeAnalysis.SetsRequiredMembers] public C(int x) { X = x; R = 1; } "
            + "public required int R { get; set; } [Neemle.JsonLite.JsonLiteRequired] public int X { get; } }");

        Accepted(run);
        CodeText.Contains("MissingRequired(\"App.C\", \"x\")", run.Text);
    }

    [Fact]
    public void A_constructor_parameter_bound_to_an_ignored_member_does_not_assign_a_required_get_only_member()
    {
        var run = RunRoot("public sealed class C { public C(int hidden = 0) { } [Neemle.JsonLite.JsonLiteIgnore] public int Hidden { get; } "
            + "[Neemle.JsonLite.JsonLiteRequired] public int X { get; } }");

        Refused(run, "X");
    }

    [Fact]
    public void The_descriptor_is_an_error_of_the_JsonLite_category_and_is_one_of_the_diagnostics_the_emitter_lists()
    {
        var descriptor = JsonLiteDiagnostics.RequiredUnassignable;

        Assert.Equal("JSONLITE009", descriptor.Id);
        Assert.Equal("Required member cannot be assigned", descriptor.Title.ToString());
        Assert.Equal("JsonLite", descriptor.Category);
        Assert.Equal(DiagnosticSeverity.Error, descriptor.DefaultSeverity);
        Assert.True(descriptor.IsEnabledByDefault);
        Assert.Contains(descriptor, JsonLiteDiagnostics.All);
        Assert.Equal(Enumerable.Range(1, 9).Select(i => $"JSONLITE{i:000}"), JsonLiteDiagnostics.All.Select(d => d.Id));
    }
}
