using System.Text;
using Microsoft.CodeAnalysis;
using Neemle.JsonLite.Emit;
using Xunit;

namespace Neemle.JsonLite.Tests;

// JSON-7: planning one type is linear in its number of properties; how the cost follows the input is asserted as a number of
// operations in OperationCountTests (Algorithms.cs), not as a duration or a number of bytes, which depend on the machine. These
// plan a class of thousands of properties of each shape the quadratic code was in (plain, required, constructor, a case-insensitive
// bucket, overrides) and assert only the OUTPUT: every member, in declaration order, and its binding. They are there so the
// helpers are also seen working on real symbols at a size where a mistake of order or grouping would show.
public sealed partial class GeneratorTests
{
    private static int ScaleCountOf(string shape) => shape switch
    {
        "case" => 2_000,
        _ => 20_000,
    };

    // Only the cancellation guard of a run: a planner that does not end fails the test, it never hangs the run.
    private static readonly TimeSpan ScaleGuard = TimeSpan.FromMinutes(10);

    // A 16-character name, distinct for every i below 32768 and different from every other only in case: 'x' then fifteen
    // letters, each upper case when its bit of i is set. Every name is its own JSON name (it starts in lower case).
    private static string CasePermutation(int i)
    {
        var name = new char[16];
        name[0] = 'x';
        for (var k = 0; k < 15; k++) name[k + 1] = (char)((i >> k & 1) == 1 ? 'A' + k : 'a' + k);
        return new string(name);
    }

    private static bool IsIgnoredOverride(int i) => i % 7 == 0;

    private static string ScaleSource(string shape)
    {
        var count = ScaleCountOf(shape);
        var source = new StringBuilder();
        switch (shape)
        {
            case "plain":
                source.Append("public sealed class Big {\n");
                for (var i = 0; i < count; i++) source.Append("public int P").Append(i).Append(" { get; set; }\n");
                break;
            case "required":
                source.Append("public sealed class Big {\n");
                for (var i = 0; i < count; i++) source.Append("public required int P").Append(i).Append(" { get; set; }\n");
                break;
            case "constructor":
                source.Append("public sealed class Big {\n");
                for (var i = 0; i < count; i++) source.Append("public int P").Append(i).Append(" { get; }\n");
                source.Append("public Big(");
                for (var i = 0; i < count; i++) source.Append(i == 0 ? "" : ", ").Append("int p").Append(i);
                source.Append(") {\n");
                for (var i = 0; i < count; i++) source.Append("P").Append(i).Append(" = p").Append(i).Append(";\n");
                source.Append("}\n");
                break;
            case "case":
                // One case-insensitive bucket of slots, and a parameter for each, of exactly the name of its slot.
                source.Append("public sealed class Big {\n");
                for (var i = 0; i < count; i++) source.Append("public int ").Append(CasePermutation(i)).Append(" { get; }\n");
                source.Append("public Big(");
                for (var i = 0; i < count; i++) source.Append(i == 0 ? "" : ", ").Append("int ").Append(CasePermutation(i));
                source.Append(") {\n");
                for (var i = 0; i < count; i++)
                    source.Append("this.").Append(CasePermutation(i)).Append(" = ").Append(CasePermutation(i)).Append(";\n");
                source.Append("}\n");
                break;
            case "override":
                source.Append("public class Root {\n");
                for (var i = 0; i < count; i++) source.Append("public virtual int P").Append(i).Append(" { get; set; }\n");
                source.Append("}\npublic sealed class Big : Root {\n");
                for (var i = 0; i < count; i++)
                    source.Append(IsIgnoredOverride(i) ? "[Neemle.JsonLite.JsonLiteIgnore] " : "").Append("public override int P").Append(i)
                        .Append(" { get => base.P").Append(i).Append("; set => base.P").Append(i).Append(" = value; }\n");
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(shape), shape, null);
        }
        return source.Append("}\n").ToString();
    }

    [Theory]
    [InlineData("plain")]
    [InlineData("required")]
    [InlineData("constructor")]
    [InlineData("case")]
    [InlineData("override")]
    public void A_class_of_thousands_of_properties_is_planned_with_every_member_in_its_place(string shape)
    {
        var count = ScaleCountOf(shape);
        var compilation = Compile(ScaleSource(shape));
        var (plan, _, _) = PlanSymbols(compilation, ScaleGuard, new ITypeSymbol[] { Type(compilation, "Big") });

        // The output first: nothing reported, every member that is not ignored, in declaration order, and its binding.
        Assert.Empty(plan.Diagnostics);
        var big = Assert.Single(plan.Types, t => t.Kind == ShapeKind.Object);
        var kept = Enumerable.Range(0, count).Where(i => shape != "override" || !IsIgnoredOverride(i)).ToList();
        var clrNames = kept.Select(i => shape == "case" ? CasePermutation(i) : "P" + i).ToList();
        Assert.Equal(clrNames, big.Members.Select(m => m.ClrName));
        Assert.Equal(kept.Select(i => shape == "case" ? CasePermutation(i) : "p" + i), big.Members.Select(m => m.JsonName));
        var arguments = big.Creation!.Arguments.ToList();
        var initializers = big.Creation.Initializers.ToList();
        if (shape is "constructor" or "case")
        {
            Assert.Equal(Enumerable.Range(0, count), arguments.Select(a => a.Member));
            Assert.All(big.Members, m => Assert.Equal(Assign.Constructor, m.Assign));
            Assert.Empty(initializers);
        }
        else
        {
            Assert.Empty(arguments);
            Assert.All(big.Members, m => Assert.Equal(Assign.Setter, m.Assign));
            if (shape == "required") Assert.Equal(clrNames.Select((name, index) => (name, index)), initializers.Select(x => (x.ClrName, x.Member)));
            else Assert.Empty(initializers);
        }
    }

    // JSON-10: one property overridden at each level of a chain of 8,000 types, planned on real symbols; the cost of finding the roots
    // is asserted in OperationCountTests.
    [Fact]
    public void A_property_overridden_at_each_level_of_a_deep_chain_is_planned_as_one_slot()
    {
        const int levels = 8_000;
        var source = new StringBuilder("namespace App;\npublic class C0 { public virtual int X { get; set; } }\n");
        for (var i = 1; i <= levels; i++)
        {
            var attribute = i == levels ? "[Neemle.JsonLite.JsonLiteName(\"deep\")] " : i == levels / 2 ? "[Neemle.JsonLite.JsonLiteRequired] " : "";
            source.Append("public class C").Append(i).Append(" : C").Append(i - 1).Append(" { ").Append(attribute)
                .Append("public override int X { get; set; } }\n");
        }
        var compilation = Compile(source.ToString());
        var (plan, _, _) = PlanSymbols(compilation, ScaleGuard, new ITypeSymbol[] { Type(compilation, "App.C" + levels) });

        // One object with one member. Its name comes from the most derived level that carries one (C8000) and its required marker
        // from the middle one, which holds only when all 8,001 declarations are in the group of the root.
        Assert.Empty(plan.Diagnostics);
        var shape = Assert.Single(plan.Types, t => t.Kind == ShapeKind.Object);
        var member = Assert.Single(shape.Members);
        Assert.Equal("X", member.ClrName);
        Assert.Equal("deep", member.JsonName);
        Assert.True(member.Required);
        Assert.Equal(Assign.Setter, member.Assign);
    }
}
