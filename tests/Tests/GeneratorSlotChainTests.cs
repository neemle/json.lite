using Microsoft.CodeAnalysis;
using Neemle.JsonLite.Emit;
using Xunit;

namespace Neemle.JsonLite.Tests;

// JSON-10: the root of an override is found once per symbol (RootOf is memoised for one ResolveSlots). These pin what the walk up
// the chain gave on chain shapes, as the members the plan holds: which declaration's attribute wins (the name and the required
// marker come from the most derived declaration of the slot that carries one), which declarations make one slot, and the order.
// A memo that answered a wrong root for a symbol (written back for the first symbol only, or for the wrong ones) splits a slot or
// joins two, and these see it. All of them pass on main's code before the memo.
public sealed partial class GeneratorTests
{
    private const string ChainName = "Neemle.JsonLite.JsonLiteName";

    private static List<(string Clr, string Json, bool Required)> ChainMembers(string source, string root)
    {
        var compilation = Compile(source);
        var (plan, _, _) = PlanSymbols(compilation, TimeSpan.FromSeconds(60), new ITypeSymbol[] { Type(compilation, root) });
        Assert.Empty(plan.Diagnostics);
        return Assert.Single(plan.Types, t => t.Kind == ShapeKind.Object).Members.Select(m => (m.ClrName, m.JsonName, m.Required)).ToList();
    }

    public static IEnumerable<object[]> Chains() => new[]
    {
        // An override at every level; the name is the most derived one that carries a name, the marker the one in the middle.
        new object[] { "every-level",
            "public class C0 { public virtual int X { get; set; } } public class C1 : C0 { public override int X { get; set; } }"
            + $" public class C2 : C1 {{ [{ChainName}(\"two\")] public override int X {{ get; set; }} }} public class C3 : C2 {{ [Neemle.JsonLite.JsonLiteRequired] public override int X {{ get; set; }} }}"
            + " public class C4 : C3 { public override int X { get; set; } }",
            "C4", "X|two|True" },
        // Levels that do not override at all sit between the ones that do.
        new object[] { "levels-skipped",
            "public class C0 { public virtual int X { get; set; } } public class C1 : C0 { } "
            + $"public class C2 : C1 {{ [{ChainName}(\"two\")] public override int X {{ get; set; }} }} public class C3 : C2 {{ }} public class C4 : C3 {{ }}",
            "C4", "X|two|False" },
        // An ignore attribute in the middle decides, and a Never above it overrides it.
        new object[] { "ignore-in-the-middle",
            "public class C0 { public virtual int X { get; set; } public virtual int Y { get; set; } } "
            + "public class C1 : C0 { [Neemle.JsonLite.JsonLiteIgnore] public override int X { get; set; } } public class C2 : C1 { public override int X { get; set; } public override int Y { get; set; } }",
            "C2", "Y|y|False" },
        new object[] { "never-above-an-ignore",
            "public class C0 { public virtual int X { get; set; } } public class C1 : C0 { [Neemle.JsonLite.JsonLiteIgnore] public override int X { get; set; } } "
            + "public class C2 : C1 { [Neemle.JsonLite.JsonLiteIgnore(Neemle.JsonLite.JsonLiteIgnoreCondition.Never)] public override int X { get; set; } }",
            "C2", "X|x|False" },
        // A member that hides starts a slot of its own; what it hides, and the chain below it, give it nothing.
        new object[] { "new-in-the-middle",
            $"public class C0 {{ [{ChainName}(\"old\")] public virtual int X {{ get; set; }} }} public class C1 : C0 {{ public override int X {{ get; set; }} }} "
            + $"public class C2 : C1 {{ [{ChainName}(\"fresh\")] public new virtual int X {{ get; set; }} }} public class C3 : C2 {{ public override int X {{ get; set; }} }}",
            "C3", "X|fresh|False" },
        // Two properties overridden at different depths of one chain keep the order of their roots.
        new object[] { "two-properties-at-different-depths",
            "public class C0 { public virtual int X { get; set; } public virtual int Y { get; set; } } "
            + $"public class C1 : C0 {{ [{ChainName}(\"x1\")] public override int X {{ get; set; }} }} "
            + $"public class C2 : C1 {{ [{ChainName}(\"y2\")] public override int Y {{ get; set; }} }}",
            "C2", "X|x1|False;Y|y2|False" },
        // A constructed generic base: the chain passes through Gen<int>.
        new object[] { "generic-base",
            $"public class Gen<T> {{ public virtual T? V {{ get; set; }} }} public class Mid : Gen<int> {{ [{ChainName}(\"vv\")] public override int V {{ get; set; }} }} public class Leaf : Mid {{ public override int V {{ get; set; }} }}",
            "Leaf", "V|vv|False" },
    };

    [Theory]
    [MemberData(nameof(Chains))]
    public void The_root_of_an_override_is_the_same_whatever_the_shape_of_the_chain(string label, string source, string root, string expected)
    {
        var members = ChainMembers(source, root);
        Assert.True(expected == string.Join(";", members.Select(m => $"{m.Clr}|{m.Json}|{m.Required}")),
            $"{label}: {string.Join(";", members.Select(m => $"{m.Clr}|{m.Json}|{m.Required}"))}");
    }
}
