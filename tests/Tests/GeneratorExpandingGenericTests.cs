using System.Collections.Immutable;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Neemle.JsonLite.Emit;
using Neemle.JsonLite.Generator;
using Xunit;

namespace Neemle.JsonLite.Tests;

// Carried over verbatim from the first branch of JSON-4 (bug/JSON-4-expanding-generic), with the one assertion adapted below.
// JSON-4: an expanding generic type (Node<T> holding Node<List<T>>) is a new closed type at every level, so the planner's
// cycle guard (the same closed type met again) never fires. The planner stops at a depth and a type size instead, reports
// JSONLITE001 and plans no further. A fatal stack overflow cannot be caught in the process, so no run below can depend on
// catching one: every run is bounded by a cancellation token and by a join, on a thread with a stack so large that the
// guard runs out long before it does. A planner that does not stop then fails the test (cancelled, or not joined), where
// on the default stack it kills the test host (the unfixed planner did, with the second reported shape).
public sealed partial class GeneratorTests
{
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(20);

    // Only address space is reserved for it. A walk that does not stop costs more time at every level (its type names grow),
    // and 16 MB was used up inside the guard by some shapes: the unfixed planner then killed the test host after all.
    private const int StackBytes = 512 * 1024 * 1024;

    private const string ReviewerNode = """
        namespace ExpandingCodec;
        public sealed record Node<T>(string Name, System.Collections.Generic.IReadOnlyList<Node<System.Collections.Generic.List<T>>>? Children);
        """;

    private const string ProbeShape = """
        namespace Probe;
        public sealed class Leaf { public string? A { get; set; } }
        public sealed class Node<T>
        {
            public System.Collections.Generic.IReadOnlyList<Node<System.Collections.Generic.List<T>>>? Kids { get; set; }
            public T? V { get; set; }
        }
        public sealed class Root { public Node<Leaf>? N { get; set; } }
        """;

    // Each of these never ends: the type grows by one part at every level, through a swap of the arguments, through two
    // types, through a nested type, through three members, or through an array. A family whose type size doubles at every
    // level is not among them on purpose: without the part count it would format a type of 2^64 parts and take the host
    // down. It is tested finite (A_finite_chain_that_grows_by_a_factor...), where the same defect is only a failed assert.
    public static TheoryData<string, string> EndlessFamilies => new()
    {
        { "one step", "public sealed class Node<T> { public Node<System.Collections.Generic.List<T>>? Next { get; set; } } public sealed class Root { public Node<int>? N { get; set; } }" },
        { "swapped arguments", "public sealed class A<T, U> { public A<U, System.Collections.Generic.List<T>>? Next { get; set; } } public sealed class Root { public A<int, string>? N { get; set; } }" },
        { "two types", "public sealed class A<T> { public B<T>? B { get; set; } } public sealed class B<T> { public A<System.Collections.Generic.List<T>>? A { get; set; } } public sealed class Root { public A<int>? N { get; set; } }" },
        { "nested type", "public sealed class Outer<T> { public sealed class Inner { public Outer<System.Collections.Generic.List<T>>.Inner? Next { get; set; } } } public sealed class Root { public Outer<int>.Inner? N { get; set; } }" },
        { "three members", "public sealed class Node<T> { public Node<System.Collections.Generic.List<T>>? L { get; set; } public Node<T[]>? A { get; set; } public Node<System.Collections.Generic.Dictionary<string, T>>? D { get; set; } } public sealed class Root { public Node<int>? N { get; set; } }" },
        { "array", "public sealed class Node<T> { public Node<T[]>? Next { get; set; } } public sealed class Root { public Node<int>? N { get; set; } }" },
    };

    private static (T? Value, Exception? Error) Bounded<T>(Func<CancellationToken, T> work)
    {
        using var cancel = new CancellationTokenSource(Guard);
        T? value = default;
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { value = work(cancel.Token); }
            catch (Exception e) { error = e; }
        }, StackBytes) { IsBackground = true };
        thread.Start();
        Assert.True(thread.Join(Guard + TimeSpan.FromSeconds(30)), "the planner did not stop");
        return (value, error);
    }

    private static (ImmutableArray<Diagnostic> Diagnostics, string Text, Exception? Error) RunBounded(string source,
        params (string Key, string Value)[] properties)
    {
        var compilation = Compile(source);
        var (result, error) = Bounded(token =>
        {
            var driver = CSharpGeneratorDriver.Create(
                new[] { new JsonLiteGenerator().AsSourceGenerator() },
                parseOptions: new CSharpParseOptions(LanguageVersion.Preview),
                optionsProvider: new Options(properties.ToDictionary(p => "build_property." + p.Key, p => p.Value)));
            var ran = driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diagnostics, token);
            var run = ran.GetRunResult();
            return (diagnostics, output.SyntaxTrees.Skip(1).Select(t => t.ToString()).FirstOrDefault() ?? "",
                run.Results.Select(r => r.Exception).FirstOrDefault(e => e is not null));
        });
        return (result.diagnostics.IsDefault ? ImmutableArray<Diagnostic>.Empty : result.diagnostics, result.Item2 ?? "",
            error ?? result.Item3);
    }

    private static JsonLitePlan PlanBounded(Compilation compilation, params string[] roots)
    {
        var (plan, error) = Bounded(token => JsonLiteEmitter.Plan(compilation, roots.Select(r => (ITypeSymbol)Type(compilation, r)),
            JsonLiteEmitOptions.Default, token));
        Assert.True(error is null, error?.ToString());
        return plan!;
    }

    private static void EndsWithOneDiagnostic(ImmutableArray<Diagnostic> diagnostics)
    {
        var reported = diagnostics.Where(d => d.Id == "JSONLITE001").ToList();
        Assert.Single(reported);
        Assert.Contains("expanding generic type", reported[0].GetMessage());
        Assert.All(diagnostics, d => Assert.StartsWith("JSONLITE", d.Id));
    }

    [Fact]
    public void An_expanding_generic_body_ends_with_a_diagnostic_and_the_generator_does_not_throw()
    {
        // The reviewer's order: a warm run over the form that does not expand, then the expanding form under a guard.
        var warm = RunBounded("[assembly: Neemle.JsonLite.JsonLiteRoot(typeof(ExpandingCodec.Node<int>))]\n" + ReviewerNode.Replace("Node<System.Collections.Generic.List<T>>", "Node<T>"));
        Assert.Null(warm.Error);
        Assert.Empty(warm.Diagnostics);
        Assert.NotEqual("", warm.Text);

        var run = RunBounded("[assembly: Neemle.JsonLite.JsonLiteRoot(typeof(ExpandingCodec.Node<int>))]\n" + ReviewerNode);
        Assert.True(run.Error is null, run.Error?.ToString());
        EndsWithOneDiagnostic(run.Diagnostics);
    }

    [Fact]
    public void An_expanding_generic_behind_a_member_is_planned_in_bounded_time_without_a_stack_overflow()
    {
        var compilation = Compile(ProbeShape);
        var plan = PlanBounded(compilation, "Probe.Root");
        EndsWithOneDiagnostic(plan.Diagnostics);
        Assert.Empty(plan.RegisteredTypes);
    }

    [Theory]
    [MemberData(nameof(EndlessFamilies))]
    public void Every_kind_of_endless_family_ends_with_one_diagnostic(string name, string source)
    {
        _ = name;
        var run = RunBounded("[assembly: Neemle.JsonLite.JsonLiteRoot(typeof(Root))]\n" + source);
        Assert.True(run.Error is null, run.Error?.ToString());
        EndsWithOneDiagnostic(run.Diagnostics);
    }

    [Fact]
    public void A_finite_generic_graph_is_planned_however_it_nests_its_closed_types()
    {
        const string source = """
            [assembly: Neemle.JsonLite.JsonLiteRoot(typeof(Box<Box<Box<Box<Box<Box<Box<Box<Box<int>>>>>>>>>))]
            [assembly: Neemle.JsonLite.JsonLiteRoot(typeof(Wrapper<string>))]
            [assembly: Neemle.JsonLite.JsonLiteRoot(typeof(Tree<Box<int>>))]
            public sealed class Box<T> { public T? Value { get; set; } }
            public sealed class Wrapper<T> { public T? V { get; set; } public Wrapper<int>? Inner { get; set; } }
            public sealed class Tree<T> { public T? V { get; set; } public System.Collections.Generic.List<Tree<T>>? Children { get; set; } }
            """;
        var run = RunBounded(source);
        Assert.True(run.Error is null, run.Error?.ToString());
        Assert.Empty(run.Diagnostics);
        CodeText.Contains("JsonCodec<global::Box<global::Box<global::Box<global::Box<global::Box<global::Box<global::Box<global::Box<global::Box<int>>>>>>>>>>.Register", run.Text);
        CodeText.Contains("JsonCodec<global::Wrapper<int>>.Register", run.Text);
        CodeText.Contains("JsonCodec<global::Tree<global::Box<int>>>.Register", run.Text);
    }

    [Theory]
    [InlineData(60, 0)]
    [InlineData(70, 1)]
    public void A_chain_of_types_nested_more_than_sixty_four_deep_is_a_limit_not_a_loop(int length, int reported)
    {
        var source = new StringBuilder("[assembly: Neemle.JsonLite.JsonLiteRoot(typeof(C0))]\n");
        for (var i = 0; i < length; i++)
            source.Append($"public sealed class C{i} {{ public C{i + 1}? Next {{ get; set; }} }}\n");
        source.Append($"public sealed class C{length} {{ public int A {{ get; set; }} }}\n");
        var run = RunBounded(source.ToString());
        Assert.True(run.Error is null, run.Error?.ToString());
        Assert.Equal(reported, run.Diagnostics.Count(d => d.Id == "JSONLITE001"));
        if (reported == 0) CodeText.Contains("JsonCodec<global::C0>.Register", run.Text);
        else Assert.Equal("", run.Text);
    }

    [Theory]
    [InlineData(2, 12, 1)]
    [InlineData(12, 4, 1)]
    [InlineData(2, 5, 0)]
    public void A_finite_chain_that_grows_by_a_factor_at_every_level_is_cut_at_the_part_limit_before_it_is_formatted(int arity,
        int length, int reported)
    {
        var arguments = string.Join(", ", Enumerable.Repeat("T", arity));
        var parameters = string.Join(", ", Enumerable.Range(0, arity).Select(i => "P" + i));
        var source = new StringBuilder("[assembly: Neemle.JsonLite.JsonLiteRoot(typeof(N0<int>))]\n");
        source.Append($"public sealed class Wide<{parameters}> {{ public P0? X {{ get; set; }} }}\n");
        for (var i = 0; i < length; i++)
            source.Append($"public sealed class N{i}<T> {{ public N{i + 1}<Wide<{arguments}>>? Next {{ get; set; }} }}\n");
        source.Append($"public sealed class N{length}<T> {{ public T? V {{ get; set; }} }}\n");
        var run = RunBounded(source.ToString());
        Assert.True(run.Error is null, run.Error?.ToString());
        Assert.Equal(reported, run.Diagnostics.Count(d => d.Id == "JSONLITE001"));
        if (reported == 0) CodeText.Contains("JsonCodec<global::N0<int>>.Register", run.Text);
        else Assert.Equal("", run.Text);
    }

    // D0<int> derives from D1<Pair<int, int>>, which derives from D2<Pair<Pair<int, int>, Pair<int, int>>>, and so on: a
    // base type, and the type of a member inherited through the chain, is the argument substituted at every step, so it is
    // exponentially larger than the source text that names it.
    private static string DoublingBases(int levels, string lastMember)
    {
        var source = new StringBuilder("public sealed class Pair<A, B> { }\n");
        for (var i = 0; i < levels; i++) source.Append($"public class D{i}<T> : D{i + 1}<Pair<T, T>> {{ }}\n");
        source.Append($"public class D{levels}<T> {{ {lastMember} }}\npublic sealed class Root : D0<int> {{ }}\n");
        return source.ToString();
    }

    [Fact]
    public void A_huge_constructed_root_handed_to_Plan_is_cut_before_it_is_walked_or_formatted()
    {
        const int levels = 17;
        var compilation = Compile(DoublingBases(levels, "public T Value { get; set; }"));
        var (result, error) = Bounded(token =>
        {
            // The root is the last base type, an argument of 2^17 parts. Its symbols are built before the planner is measured.
            var huge = Type(compilation, "Root").BaseType!;
            while (huge.BaseType is { SpecialType: not SpecialType.System_Object } next) huge = next;
            var before = GC.GetAllocatedBytesForCurrentThread();
            var plan = JsonLiteEmitter.Plan(compilation, new ITypeSymbol[] { huge }, JsonLiteEmitOptions.Default, token);
            return (plan, Allocated: GC.GetAllocatedBytesForCurrentThread() - before);
        });
        Assert.True(error is null, error?.ToString());
        Assert.True(result.Allocated < 2_000_000, $"the planner allocated {result.Allocated} bytes");
        EndsWithOneDiagnostic(result.plan!.Diagnostics);
        Assert.Contains("global::D17<T>", result.plan.Diagnostics[0].GetMessage());
        Assert.Empty(result.plan.RegisteredTypes);
    }

    [Fact]
    public void An_inherited_array_type_that_is_cut_is_named_by_its_element_definition()
    {
        var plan = PlanBounded(Compile(DoublingBases(12, "public T[] Value { set { } }")), "Root");
        EndsWithOneDiagnostic(plan.Diagnostics);
        Assert.Contains("'global::Pair<A, B>[]'", plan.Diagnostics[0].GetMessage());
    }

    [Fact]
    public void A_pointer_met_at_the_depth_limit_is_cut_and_named_by_its_kind()
    {
        var source = new StringBuilder();
        for (var i = 0; i < 63; i++)
            source.Append($"public sealed class C{i} {{ public C{i + 1}? Next {{ get; set; }} }}\n");
        source.Append("public unsafe sealed class C63 { public int* P { get; set; } }\n");
        var plan = PlanBounded(Compile(source.ToString(), allowUnsafe: true), "C0");
        EndsWithOneDiagnostic(plan.Diagnostics);
        Assert.Contains("'Pointer'", plan.Diagnostics[0].GetMessage());
    }

    [Fact]
    public void Planning_stops_at_the_limit_so_the_order_of_the_roots_decides_what_is_planned()
    {
        var compilation = Compile("""
            public sealed class Plain { public int A { get; set; } }
            public sealed class Node<T> { public Node<System.Collections.Generic.List<T>>? Next { get; set; } }
            public sealed class Holder { public Node<int>? N { get; set; } }
            """);
        var before = PlanBounded(compilation, "Plain", "Holder");
        EndsWithOneDiagnostic(before.Diagnostics);
        // Adapted from the first branch of this item: an exhausted plan carries no type at all (a completed shape may name a
        // shape that was abandoned), so what the order of the roots decides is only which root reports the limit.
        Assert.Empty(before.RegisteredTypes);

        var after = PlanBounded(compilation, "Holder", "Plain");
        EndsWithOneDiagnostic(after.Diagnostics);
        Assert.Empty(after.RegisteredTypes);
    }
}
