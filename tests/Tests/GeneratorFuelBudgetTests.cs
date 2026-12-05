using System.Diagnostics;
using System.Text;
using Microsoft.CodeAnalysis;
using Neemle.JsonLite.Emit;
using Xunit;

namespace Neemle.JsonLite.Tests;

// JSON-4, the rebuilt item: the planner has ONE choke point (Planner.Admit) that counts the parts of a type before anything
// formats or walks it, and a planner-wide budget (fuel, and a number of distinct closed types). These tests pin the limits
// from both sides, the wide fan that the per-type limits never reached, and what an exhausted plan is. Every run is bounded by
// a cancellation token and a join on a thread with a large stack, as in GeneratorExpandingGenericTests.
public sealed partial class GeneratorTests
{
    // The cancellation guard of a run that must end by a limit. A correct planner needs about one second for the largest of them
    // on a developer machine; the guard is there to stop a planner that does not end, so it is generous for a slow shared runner
    // (a planner that regressed is still cancelled, and the host is safe, only a few seconds later).
    private static readonly TimeSpan FanGuard = TimeSpan.FromSeconds(30);

    private static (T? Value, Exception? Error) BoundedWithin<T>(TimeSpan guard, Func<CancellationToken, T> work)
    {
        using var cancel = new CancellationTokenSource(guard);
        T? value = default;
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { value = work(cancel.Token); }
            catch (Exception e) { error = e; }
        }, StackBytes) { IsBackground = true };
        thread.Start();
        Assert.True(thread.Join(guard + TimeSpan.FromSeconds(30)), "the planner did not stop");
        return (value, error);
    }

    private static (JsonLitePlan Plan, long Allocated, TimeSpan Elapsed) PlanSymbols(Compilation compilation, TimeSpan guard,
        IEnumerable<ITypeSymbol> roots)
    {
        var (result, error) = BoundedWithin(guard, token =>
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            var clock = Stopwatch.StartNew();
            var plan = JsonLiteEmitter.Plan(compilation, roots, JsonLiteEmitOptions.Default, token);
            return (plan, GC.GetAllocatedBytesForCurrentThread() - before, clock.Elapsed);
        });
        Assert.True(error is null, error?.ToString());
        return result;
    }

    private static void ExhaustedWithOneDiagnostic(JsonLitePlan plan, string limit)
    {
        var reported = Assert.Single(plan.Diagnostics, d => d.Id == "JSONLITE001");
        Assert.Contains(limit, reported.GetMessage());
        Assert.Contains("expanding generic type", reported.GetMessage());
        Assert.Empty(plan.Types);
        Assert.Empty(plan.RegisteredTypes);
    }

    // L0<T> holds L1<Pair<T, int>> and L1<Pair<T, long>>, and so on to Ln: every path is shallow and every type small, and the
    // plan holds 2^(n+2) - 3 distinct closed types. n = 8 is 1021 types, n = 16 is 262141, n = 32 is 2^34 - 3.
    private static string FanSource(int n)
    {
        var source = new StringBuilder("namespace Fan;\npublic sealed class Pair<A, B> { public A? X { get; set; } public B? Y { get; set; } }\n");
        for (var k = 0; k < n; k++)
            source.Append($"public sealed class L{k}<T> {{ public L{k + 1}<Pair<T, int>>? A {{ get; set; }} public L{k + 1}<Pair<T, long>>? B {{ get; set; }} }}\n");
        source.Append($"public sealed class L{n}<T> {{ public T? V {{ get; set; }} }}\n");
        return source.ToString();
    }

    private static ITypeSymbol FanRoot(Compilation compilation) =>
        Type(compilation, "Fan.L0`1").Construct(compilation.GetSpecialType(SpecialType.System_Int32));

    [Fact]
    public void A_wide_fan_that_stays_below_the_limits_is_planned_whole()
    {
        var compilation = Compile(FanSource(8));
        var (plan, allocated, elapsed) = PlanSymbols(compilation, FanGuard, new[] { FanRoot(compilation) });
        Assert.Empty(plan.Diagnostics);
        Assert.Equal((1 << 10) - 3, plan.RegisteredTypes.Length);
        Assert.True(elapsed < FanGuard && allocated < 256L * 1024 * 1024, $"{elapsed}, {allocated} bytes");
    }

    // n = 16 and 20 are cut by the number of distinct closed types (the walk is 2n + 2 deep at most); at n = 32 the first
    // descent is 66 types deep, which the depth limit ends before the type cap is reached.
    [Theory]
    [InlineData(16, "distinct closed types")]
    [InlineData(20, "distinct closed types")]
    [InlineData(32, "types deep")]
    public void A_wide_fan_of_shallow_small_types_ends_with_one_diagnostic_at_a_limit(int n, string limit)
    {
        var compilation = Compile(FanSource(n));
        var (plan, allocated, elapsed) = PlanSymbols(compilation, FanGuard, new[] { FanRoot(compilation) });
        ExhaustedWithOneDiagnostic(plan, limit);
        Assert.True(elapsed < FanGuard && allocated < 512L * 1024 * 1024, $"{elapsed}, {allocated} bytes");
    }

    private static string ManyClasses(int count)
    {
        var source = new StringBuilder();
        for (var i = 0; i < count; i++) source.Append($"public sealed class C{i} {{ public int A {{ get; set; }} }}\n");
        return source.ToString();
    }

    [Theory]
    [InlineData(8191, false)]
    [InlineData(8192, true)]
    public void The_plan_may_hold_8192_distinct_closed_types_and_not_one_more(int classes, bool exhausted)
    {
        // The classes and int are the distinct closed types: 8191 + 1 is the limit.
        var compilation = Compile(ManyClasses(classes));
        var (plan, _, _) = PlanSymbols(compilation, TimeSpan.FromSeconds(60),
            Enumerable.Range(0, classes).Select(i => (ITypeSymbol)Type(compilation, "C" + i)));
        if (exhausted) ExhaustedWithOneDiagnostic(plan, "8192 distinct closed types");
        else
        {
            Assert.Empty(plan.Diagnostics);
            Assert.Equal(classes, plan.RegisteredTypes.Length);
        }
    }

    [Fact]
    public void A_few_hundred_real_distinct_closed_types_are_planned_by_the_generator()
    {
        // 100 classes, each used plain, in a list and in a dictionary: 300 closed types, plus the holder, int and string.
        const int count = 100;
        var source = new StringBuilder("[assembly: Neemle.JsonLite.JsonLiteRoot(typeof(Holder))]\npublic sealed class Holder\n{\n");
        for (var i = 0; i < count; i++)
            source.Append($"    public C{i}? P{i} {{ get; set; }}\n    public System.Collections.Generic.List<C{i}>? L{i} {{ get; set; }}\n"
                + $"    public System.Collections.Generic.Dictionary<string, C{i}>? D{i} {{ get; set; }}\n");
        source.Append("}\n");
        for (var i = 0; i < count; i++)
            source.Append($"public sealed class C{i} {{ public int A {{ get; set; }} public string? Name {{ get; set; }} }}\n");
        var run = RunBounded(source.ToString());
        Assert.True(run.Error is null, run.Error?.ToString());
        Assert.Empty(run.Diagnostics);
        CodeText.Contains("JsonCodec<global::C99>.Register", run.Text);
        CodeText.Contains("JsonCodec<global::Holder>.Register", run.Text);
    }

    private static string ManyParameters(int count)
    {
        var parameters = string.Join(", ", Enumerable.Range(0, count).Select(i => "T" + i));
        return $"public sealed class Many{count}<{parameters}> {{ }}\n";
    }

    private static INamedTypeSymbol ManyOf(Compilation compilation, int count) => Type(compilation, "Many" + count + "`" + count);

    [Theory]
    [InlineData(255, false)]
    [InlineData(256, true)]
    public void A_type_may_have_256_parts_and_not_one_more(int arguments, bool exhausted)
    {
        // The generic type is one part and each of its arguments is another: 1 + 255 is the limit.
        var compilation = Compile(ManyParameters(arguments));
        var root = ManyOf(compilation, arguments).Construct(
            Enumerable.Repeat((ITypeSymbol)compilation.GetSpecialType(SpecialType.System_Int32), arguments).ToArray());
        var (plan, _, _) = PlanSymbols(compilation, Guard, new[] { root });
        if (exhausted) ExhaustedWithOneDiagnostic(plan, "more than 256 parts");
        else
        {
            Assert.Empty(plan.Diagnostics);
            Assert.Single(plan.RegisteredTypes);
        }
    }

    [Theory]
    [InlineData(7812, false)]
    [InlineData(7813, true)]
    public void The_fuel_is_2000000_parts_charged_by_every_measurement_and_not_one_more_type_of_256_parts(int roots, bool exhausted)
    {
        // Each root is a type of 256 parts, measured once: 7812 x 256 = 1,999,872 fits, 7813 x 256 = 2,000,128 does not. The
        // type cap (8192) is not reached, so it is the fuel that ends the plan.
        var source = ManyParameters(255) + ManyClasses(roots);
        var compilation = Compile(source);
        var many = ManyOf(compilation, 255);
        var integer = compilation.GetSpecialType(SpecialType.System_Int32);
        var symbols = Enumerable.Range(0, roots).Select(i => (ITypeSymbol)many.Construct(
            new ITypeSymbol[] { Type(compilation, "C" + i) }.Concat(Enumerable.Repeat((ITypeSymbol)integer, 254)).ToArray())).ToList();
        var (plan, _, _) = PlanSymbols(compilation, TimeSpan.FromSeconds(60), symbols);
        if (exhausted) ExhaustedWithOneDiagnostic(plan, "2000000 type parts");
        else
        {
            Assert.Empty(plan.Diagnostics);
            Assert.Equal(roots, plan.RegisteredTypes.Length);
        }
    }

    [Fact]
    public void A_rejected_array_nested_beyond_the_ranks_that_are_shown_is_named_in_bounded_work()
    {
        var compilation = Compile("public sealed class Holder { }");
        ITypeSymbol root = compilation.GetSpecialType(SpecialType.System_Int32);
        for (var i = 0; i < 300; i++) root = compilation.CreateArrayTypeSymbol(root);
        var (plan, allocated, _) = PlanSymbols(compilation, Guard, new[] { root });
        ExhaustedWithOneDiagnostic(plan, "more than 256 parts");
        Assert.True(allocated < 100_000, $"the planner allocated {allocated} bytes");
    }

    // Added in round 4 of the review, when a reviewer proposed that these bases must be refused; they are not (a constructed
    // base is never walked, so the work follows the length of the chain), and a member typed by the huge argument is refused
    // by its own admission.
    [Theory]
    [InlineData("public int P { get; set; }", false)]
    [InlineData("public T P { get; set; }", true)]
    public void A_chain_of_generic_bases_that_doubles_its_type_argument_costs_work_by_its_length(string member, bool exhausted)
    {
        const int levels = 400;
        var source = new System.Text.StringBuilder("public sealed class Pair<A, B> { }\n");
        for (var i = 0; i < levels; i++) source.AppendLine($"public class D{i}<T> : D{i + 1}<Pair<T, T>> {{ }}");
        source.AppendLine($"public class D{levels}<T> {{ {member} }}");
        source.AppendLine("public sealed class Root : D0<int> { }");
        var compilation = Compile(source.ToString());
        var (plan, allocated, _) = PlanSymbols(compilation, Guard, new[] { (ITypeSymbol)Type(compilation, "Root") });
        if (exhausted) ExhaustedWithOneDiagnostic(plan, "more than 256 parts");
        else
        {
            Assert.Empty(plan.Diagnostics);
            Assert.NotEmpty(plan.Types);
        }
        Assert.True(allocated < 16_000_000, $"the planner allocated {allocated} bytes");
    }

    [Fact]
    public void An_exhausted_plan_emits_nothing_even_when_a_cycle_was_interrupted()
    {
        // B completes while A is still being built; A's next member then exhausts the plan. B must not survive naming an A
        // that was abandoned, and the generator must not throw while rendering.
        var run = RunBounded("""
            [assembly: Neemle.JsonLite.JsonLiteRoot(typeof(A))]
            public sealed class B { public A? Back { get; set; } }
            public sealed class Node<T> { public Node<System.Collections.Generic.List<T>>? Next { get; set; } }
            public sealed class A { public B? Forth { get; set; } public Node<int>? Endless { get; set; } }
            """);
        Assert.True(run.Error is null, run.Error?.ToString());
        Assert.Single(run.Diagnostics, d => d.Id == "JSONLITE001");
        Assert.Equal("", run.Text);
    }

    [Fact]
    public void Cancellation_is_not_a_limit_and_propagates()
    {
        var compilation = Compile(ManyClasses(3));
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        Assert.Throws<OperationCanceledException>(() => JsonLiteEmitter.Plan(compilation,
            new ITypeSymbol[] { Type(compilation, "C0") }, JsonLiteEmitOptions.Default, cancelled.Token));
    }

    [Fact]
    public void Which_root_reports_the_limit_follows_the_order_of_the_roots_and_nothing_else_differs()
    {
        var compilation = Compile("""
            public sealed class Small { public int A { get; set; } }
            public sealed class Node<T> { public Node<System.Collections.Generic.List<T>>? Next { get; set; } }
            public sealed class First { public Node<int>? N { get; set; } }
            public sealed class Second { public Node<string>? N { get; set; } }
            """);
        var one = PlanBounded(compilation, "Small", "First", "Second");
        var other = PlanBounded(compilation, "Second", "First", "Small");
        ExhaustedWithOneDiagnostic(one, "more than 64 types deep");
        ExhaustedWithOneDiagnostic(other, "more than 64 types deep");
        Assert.Contains("global::Node<", Assert.Single(one.Diagnostics).GetMessage());
    }
}
