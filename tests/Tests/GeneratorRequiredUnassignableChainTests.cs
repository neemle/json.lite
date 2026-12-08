using Microsoft.CodeAnalysis;
using Xunit;

namespace Neemle.JsonLite.Tests;

// JSON-9, after JSON-5: a required marker is read from every declaration of a slot's chain (the virtual member, a middle override,
// the leaf), so a get-only virtual property whose override carries the marker is a required member nothing can assign.
// Also where the report points, and the types that hold the member (generic, nested, partial).
public sealed partial class GeneratorTests
{
    private const string LiteRequired = "[Neemle.JsonLite.JsonLiteRequired]";
    private const string StjRequired = "[System.Text.Json.Serialization.JsonRequired]";

    [Theory]
    [InlineData(LiteRequired)]
    [InlineData(StjRequired)]
    public void A_required_marker_on_an_override_of_a_get_only_virtual_property_is_reported(string marker)
    {
        var run = RunRoot($"public class B {{ public virtual int X {{ get; }} }} public sealed class D : B {{ {marker} public override int X {{ get; }} public int N {{ get; set; }} }}", "D");

        RefusedIn(run, "D", "X");
        CodeText.Contains("WritePropertyName(\"x\")", run.Text);
        CodeText.DoesNotContain("MissingRequired(\"App.D\", \"x\")", run.Text);
    }

    [Theory]
    [InlineData(LiteRequired)]
    [InlineData(StjRequired)]
    public void A_required_marker_on_the_virtual_member_only_is_reported_with_an_unmarked_override(string marker)
    {
        var run = RunRoot($"public class B {{ {marker} public virtual int X {{ get; }} }} public sealed class D : B {{ public override int X {{ get; }} }}", "D");

        RefusedIn(run, "D", "X");
    }

    [Theory]
    [InlineData(LiteRequired)]
    [InlineData(StjRequired)]
    public void A_required_marker_on_the_middle_declaration_of_a_chain_is_reported(string marker)
    {
        var run = RunRoot($"public class Top {{ public virtual int X {{ get; }} }} public class Mid : Top {{ {marker} public override int X {{ get; }} }} "
            + "public sealed class Leaf : Mid { public override int X { get; } }", "Leaf");

        RefusedIn(run, "Leaf", "X");
    }

    [Fact]
    public void A_required_marker_on_every_declaration_of_a_chain_is_one_report()
    {
        var run = RunRoot($"public class Top {{ {LiteRequired} public virtual int X {{ get; }} }} public class Mid : Top {{ {StjRequired} public override int X {{ get; }} }} "
            + $"public sealed class Leaf : Mid {{ {LiteRequired} {StjRequired} public override int X {{ get; }} }}", "Leaf");

        RefusedIn(run, "Leaf", "X");
        Assert.Single(run.Diagnostics);
    }

    [Theory]
    [InlineData(LiteRequired)]
    [InlineData(StjRequired)]
    public void A_required_marker_on_a_covariant_override_of_a_get_only_virtual_property_is_reported(string marker)
    {
        var run = RunRoot("public class Animal { public int Legs { get; set; } } public class Dog : Animal { public int Tail { get; set; } } "
            + $"public class B {{ public virtual Animal P {{ get; }} = new Animal(); }} public sealed class D : B {{ {marker} public override Dog P {{ get; }} = new Dog(); }}", "D");

        RefusedIn(run, "D", "P");
        // The type is the virtual member's, as it is for an override that carries no marker.
        CodeText.Contains("WritePropertyName(\"p\")", run.Text);
        CodeText.DoesNotContain("MissingRequired(\"App.D\", \"p\")", run.Text);
    }

    [Fact]
    public void A_required_marker_on_the_virtual_member_of_a_covariant_override_is_reported()
    {
        var run = RunRoot("public class Animal { public int Legs { get; set; } } public class Dog : Animal { } "
            + $"public class B {{ {LiteRequired} public virtual Animal P {{ get; }} = new Animal(); }} public sealed class D : B {{ public override Dog P {{ get; }} = new Dog(); }}", "D");

        RefusedIn(run, "D", "P");
    }

    [Theory]
    [InlineData(LiteRequired)]
    [InlineData(StjRequired)]
    public void An_override_of_a_get_only_virtual_property_that_a_constructor_parameter_binds_may_be_required(string marker)
    {
        var run = RunRoot($"public class B {{ public virtual int X {{ get; }} }} public sealed class D : B {{ public D(int x) {{ X = x; }} {marker} public override int X {{ get; }} }}", "D");

        Accepted(run);
        CodeText.Contains("MissingRequired(\"App.D\", \"x\")", run.Text);
        var (present, missing) = ReadBack(run, "App.D", "x", "{\"x\":7}", "{}");

        Assert.Equal(7, present);
        Assert.Contains("x", missing);
    }

    [Fact]
    public void A_covariant_override_that_a_constructor_parameter_binds_may_be_required()
    {
        var run = RunRoot("public class Animal { public int Legs { get; set; } } public class Dog : Animal { } "
            + $"public class B {{ public virtual Animal P {{ get; }} = new Animal(); }} public sealed class D : B {{ public D(Animal p) {{ P = (Dog)p; }} {LiteRequired} public override Dog P {{ get; }} }}", "D");

        Accepted(run);
        CodeText.Contains("MissingRequired(\"App.D\", \"p\")", run.Text);
    }

    [Fact]
    public void An_override_that_overrides_the_getter_only_of_a_settable_virtual_property_is_assigned_through_the_setter()
    {
        var run = RunRoot($"public class B {{ public virtual int X {{ get; set; }} }} public sealed class D : B {{ {LiteRequired} public override int X {{ get => base.X; }} }}", "D");

        Accepted(run);
        CodeText.Contains("MissingRequired(\"App.D\", \"x\")", run.Text);
        var (present, missing) = ReadBack(run, "App.D", "x", "{\"x\":7}", "{}");

        Assert.Equal(7, present);
        Assert.Contains("x", missing);
    }

    [Theory]
    [InlineData("public virtual int X { get; }", "public override int X { get; }")]
    [InlineData("public virtual int X => 1;", "public override int X => 2;")]
    public void An_unmarked_chain_of_get_only_properties_is_written_and_not_read_with_no_diagnostic(string virtualMember, string overrideMember)
    {
        var run = RunRoot($"public class B {{ {virtualMember} }} public sealed class D : B {{ {overrideMember} }}", "D");

        Accepted(run);
        CodeText.Contains("WritePropertyName(\"x\")", run.Text);
        CodeText.DoesNotContain("MissingRequired(\"App.D\", \"x\")", run.Text);
    }

    [Fact]
    public void Two_overrides_of_get_only_virtual_properties_are_two_reports_one_for_each()
    {
        var run = RunRoot($"public class B {{ public virtual int X {{ get; }} public virtual int Y {{ get; }} }} public sealed class D : B {{ {LiteRequired} public override int X {{ get; }} {StjRequired} public override int Y {{ get; }} }}", "D");

        RefusedIn(run, "D", "X", "Y");
        Assert.Equal(2, run.Diagnostics.Length);
    }

    // The report points at the identifier of the type that is planned (the source is: the assembly attribute on line 1, the
    // namespace on line 2, then the declaration): its first declaration when it is partial, whichever part holds the member.
    [Fact]
    public void The_report_points_at_the_identifier_of_the_type()
    {
        var run = RunRoot("// a comment line\npublic sealed class C\n{\n    [Neemle.JsonLite.JsonLiteRequired] public int X { get; }\n}\n");

        RefusedIn(run, "C", "X");
        var location = Assert.Single(run.Diagnostics).Location;
        Assert.True(location.IsInSource);
        var span = location.GetLineSpan();
        Assert.Equal((3, 20, 3, 21), (span.StartLinePosition.Line, span.StartLinePosition.Character, span.EndLinePosition.Line, span.EndLinePosition.Character));
        Assert.Equal("C", location.SourceTree!.GetText().ToString(location.SourceSpan));
    }

    [Theory]
    [InlineData("public int N { get; set; }", "[Neemle.JsonLite.JsonLiteRequired] public int X { get; }")]
    [InlineData("[Neemle.JsonLite.JsonLiteRequired] public int X { get; }", "public int N { get; set; }")]
    public void The_report_on_a_partial_type_points_at_its_first_declaration_wherever_the_member_is(string first, string second)
    {
        var run = RunRoot($"public sealed partial class C\n{{\n    {first}\n}}\n\npublic sealed partial class C\n{{\n    {second}\n}}\n");

        RefusedIn(run, "C", "X");
        var location = Assert.Single(run.Diagnostics).Location;
        Assert.True(location.IsInSource);
        var span = location.GetLineSpan();
        Assert.Equal((2, 28, 2, 29), (span.StartLinePosition.Line, span.StartLinePosition.Character, span.EndLinePosition.Line, span.EndLinePosition.Character));
        Assert.Equal("C", location.SourceTree!.GetText().ToString(location.SourceSpan));
    }

    [Fact]
    public void A_generic_holder_is_reported_for_each_closed_type_it_is_used_as()
    {
        var run = RunRoot("public sealed class Box<T> { [Neemle.JsonLite.JsonLiteRequired] public int X { get; } public T? Value { get; set; } } "
            + "public sealed class Pair { public Box<int>? A { get; set; } public Box<string>? B { get; set; } }", "Pair");

        RefusedAs(run, "Box<int>.X", "Box<string>.X");
    }

    [Fact]
    public void A_required_generic_member_of_a_closed_generic_root_is_reported()
    {
        var run = RunRoot("public sealed class Box<T> { [Neemle.JsonLite.JsonLiteRequired] public T? X { get; } }", "Box<long>");

        RefusedIn(run, "Box<long>", "X");
    }

    [Fact]
    public void A_nested_holder_is_reported_under_its_full_name()
    {
        var run = RunRoot("public sealed class Outer { public sealed class Inner { [Neemle.JsonLite.JsonLiteRequired] public int X { get; } } public Inner? Held { get; set; } }", "Outer");

        RefusedIn(run, "Outer.Inner", "X");
    }

    [Fact]
    public void A_nested_holder_inside_a_generic_type_is_reported_under_its_full_name()
    {
        var run = RunRoot("public sealed class Outer<T> { public sealed class Inner { [System.Text.Json.Serialization.JsonRequired] public int X => 1; } public Inner? Held { get; set; } }", "Outer<int>");

        RefusedIn(run, "Outer<int>.Inner", "X");
    }

    [Fact]
    public void A_holder_reached_through_a_list_and_a_dictionary_is_reported_once_for_the_type()
    {
        var run = RunRoot("public sealed class H { [Neemle.JsonLite.JsonLiteRequired] public int X { get; } } "
            + "public sealed class Root { public System.Collections.Generic.List<H>? Items { get; set; } public System.Collections.Generic.Dictionary<string, H>? Map { get; set; } }", "Root");

        RefusedIn(run, "H", "X");
        Assert.Single(run.Diagnostics);
    }
}
