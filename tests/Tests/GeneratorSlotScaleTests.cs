using System.Text;
using Microsoft.CodeAnalysis;
using Neemle.JsonLite.Emit;
using Xunit;

namespace Neemle.JsonLite.Tests;

// JSON-7: planning one type takes time linear in its number of properties. The slot resolution found the declarations of a
// root by walking the whole list of declarations once per root, and the constructor binding and the required-member
// initializers scanned a list once per parameter or name, so a class with 20,000 public properties took seconds (measured on
// main in a container: 8 to 12 s for plain properties, 21 s and 9 GB of allocation for a constructor of 20,000 parameters,
// 48 s for 20,000 overrides). Every shape below plans one class and asserts the OUTPUT (every member, in declaration order,
// and its binding) together with a time bound and, for the constructor shapes, an allocation bound. The bounds are far from
// both sides, see the constants.
public sealed partial class GeneratorTests
{
    // The number of properties of each shape. The item names 20,000, which main plans in 8 to 12 s; the shapes that main plans
    // fastest have twice that, so the bound can sit far from both sides (see ScaleBound). The overrides stay at 20,000 (main
    // needs 48 s and more for them), and the case-insensitive bucket is smaller: main's constructor binding is worse than
    // quadratic there (a scan of the bucket per parameter and, in it, a scan of every member per slot).
    private static int ScaleCountOf(string shape) => shape switch
    {
        "override" => 20_000,
        "case" => 3_000,
        _ => 40_000,
    };

    // The time bound of one plan. Measured in a container on a developer machine that other containers were loading: this
    // planner needs 0.05 to 4.3 s for the shapes (the constructor of 40,000 parameters is the slowest; 1 to 2 s on an idle
    // machine), so the bound is 3.5 times the worst; main needed 73 to 145 s there, and on an idle machine about 33 s for 40,000
    // plain properties and 84 s for the constructor, so the bound is at least 2 times below main's best. A slower runner moves
    // both sides together.
    private static readonly TimeSpan ScaleBound = TimeSpan.FromSeconds(15);

    // Only the cancellation guard of the run (a planner that regressed to quadratic work still ends, and the test then fails by
    // the bound, not by the guard).
    private static readonly TimeSpan ScaleGuard = TimeSpan.FromMinutes(10);

    // Allocated bytes on the planner's thread. Deterministic, unlike time: main's quadratic constructor binding allocated 9.25 GB
    // for 20,000 parameters, the fixed planner allocates about a quarter of a GB for 40,000.
    private const long ScaleAllocationBound = 1_000_000_000;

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
    public void A_class_of_thousands_of_properties_is_planned_in_time_linear_in_their_number(string shape)
    {
        var count = ScaleCountOf(shape);
        var compilation = Compile(ScaleSource(shape));
        var (plan, allocated, elapsed) = PlanSymbols(compilation, ScaleGuard, new ITypeSymbol[] { Type(compilation, "Big") });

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

        // Then the cost.
        Assert.True(elapsed < ScaleBound, $"{shape}: planning {count} properties took {elapsed.TotalMilliseconds:F0} ms (bound {ScaleBound.TotalMilliseconds:F0} ms) and allocated {allocated / 1048576} MB");
        if (shape is "constructor" or "case")
            Assert.True(allocated < ScaleAllocationBound, $"{shape}: planning allocated {allocated / 1048576} MB (bound {ScaleAllocationBound / 1048576} MB)");
    }

    // JSON-10: one property overridden at each level of a chain of 8,000 types. The root of each override was found by walking up
    // the chain, 32,004,000 reads of OverriddenProperty for the chain (N(N+1)/2), and planning took 1 to 3 s with the symbols
    // already bound. It is found once per symbol now (8,000 reads). Roslyn's own binding of the levels is linear but costs more than
    // the plan does (1.3 to 1.8 s cold), so it is done first, on a thread with a large stack, and only the plan is timed.
    [Fact]
    public void A_property_overridden_at_each_level_of_a_deep_chain_is_planned_in_time_linear_in_the_depth()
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
        var root = Type(compilation, "App.C" + levels);
        var (bound, bindError) = Bounded(token =>
        {
            var declarations = 0;
            for (INamedTypeSymbol? level = root; level is not null && level.SpecialType != SpecialType.System_Object; level = level.BaseType)
            {
                var x = level.GetMembers("X").OfType<IPropertySymbol>().Single();
                _ = x.OverriddenProperty;
                _ = x.GetAttributes();
                declarations++;
            }
            return declarations;
        });
        Assert.True(bindError is null, bindError?.ToString());
        Assert.Equal(levels + 1, bound);

        var (plan, allocated, elapsed) = PlanSymbols(compilation, ScaleGuard, new ITypeSymbol[] { root });

        // The output: one object with one member. Its name comes from the most derived level that carries one (C8000) and its
        // required marker from the middle one, which holds only when all 8,001 declarations are in the group of the root.
        Assert.Empty(plan.Diagnostics);
        var shape = Assert.Single(plan.Types, t => t.Kind == ShapeKind.Object);
        var member = Assert.Single(shape.Members);
        Assert.Equal("X", member.ClrName);
        Assert.Equal("deep", member.JsonName);
        Assert.True(member.Required);
        Assert.Equal(Assign.Setter, member.Assign);

        Assert.True(elapsed < TimeSpan.FromMilliseconds(500),
            $"planning a chain of {levels} overrides took {elapsed.TotalMilliseconds:F0} ms and allocated {allocated / 1048576} MB (bound 500 ms)");
        Assert.True(allocated < 100L * 1024 * 1024, $"planning a chain of {levels} overrides allocated {allocated / 1048576} MB (bound 100 MB)");
    }
}
