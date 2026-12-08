using Microsoft.CodeAnalysis;
using Neemle.JsonLite.Emit;
using Xunit;

namespace Neemle.JsonLite.Tests;

// JSON-7: the names that a more derived member hides are found by one walk of the base chain for all slots (HidingNames), where
// each slot used to walk the chain by itself. These pin the two facts that walk could get wrong without any other test noticing:
// an override of the name does not hide it, and a name that two levels hide is hidden. Both pass on main's code (the behavior
// did not change); the first is what a mutant that lets an override hide is killed by.
public sealed partial class GeneratorTests
{
    private static List<string> SerializedNames(string source, string root)
    {
        var compilation = Compile(source);
        var (plan, _, _) = PlanSymbols(compilation, TimeSpan.FromSeconds(60), new ITypeSymbol[] { Type(compilation, root) });
        return Assert.Single(plan.Types, t => t.Kind == ShapeKind.Object).Members.Select(m => m.ClrName).ToList();
    }

    [Fact]
    public void A_member_that_overrides_nothing_but_is_marked_override_does_not_hide_a_property_of_the_same_name()
    {
        // The method is an error (nothing to override) and is still an override: it is not a member the generated code would bind.
        var names = SerializedNames("public class Mid { public int P { get; set; } }\n"
            + "public sealed class Leaf : Mid { public override int P() => 1; }", "Leaf");
        Assert.Equal(new[] { "P" }, names);
    }

    [Fact]
    public void A_name_that_two_levels_hide_is_hidden_and_the_other_properties_are_written()
    {
        var names = SerializedNames("public class Base { public int P { get; set; } public int Q { get; set; } }\n"
            + "public class Mid : Base { public new int P; }\n"
            + "public sealed class Leaf : Mid { public new int P; }", "Leaf");
        Assert.Equal(new[] { "Q" }, names);
    }
}
