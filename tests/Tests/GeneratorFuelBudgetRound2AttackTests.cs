// Provenance: item JSON-4 (rebuilt on bug/JSON-2-slot-policy), pass FULL, round 2 (a reviewer-proposed test, placed unchanged; only its
// path is project layout). Split in item JSON-7 into the result (A_very_wide_root_is_rejected) and the cost
// (Rejecting_a_very_wide_root_walks_a_bounded_number_of_its_arguments): the one test mixed them, and its absolute allocation bound
// of 100,000 bytes was measured on the first plan of a process, which also pays for the JIT and the static state of Roslyn and the
// planner (PlannerWarmUp.cs), so it failed once in a loaded run (111,032 bytes). The cost is now measured on a second plan.
using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Neemle.JsonLite.Emit;
using Xunit;

namespace Neemle.JsonLite.Tests;

public sealed partial class GeneratorTests
{
    private const int WideArity = 8192;

    private static (Compilation Compilation, ITypeSymbol Root) WideRoot()
    {
        var compilation = Compile(ManyParameters(WideArity));
        var definition = Type(compilation, "Many" + WideArity + "`" + WideArity);
        var integer = compilation.GetSpecialType(SpecialType.System_Int32);
        var root = definition.Construct(Enumerable.Repeat((ITypeSymbol)integer, WideArity).ToArray());

        // Materialize the argument list before anything is measured.
        _ = root.TypeArguments.Length;
        return (compilation, root);
    }

    [Fact]
    public void A_very_wide_root_is_rejected()
    {
        var (compilation, root) = WideRoot();
        var (plan, error) = Bounded(token => JsonLiteEmitter.Plan(compilation, new[] { root }, JsonLiteEmitOptions.Default, token));

        Assert.True(error is null, error?.ToString());
        var diagnostic = Assert.Single(plan!.Diagnostics);
        Assert.Equal("JSONLITE001", diagnostic.Id);
        Assert.Contains("more than 256 parts", diagnostic.GetMessage());
        Assert.Empty(plan.Types);
        Assert.Empty(plan.RegisteredTypes);
    }

    // The result above is the same whether 257 or 8,192 arguments were looked at, so the cost has a test of its own: counting the
    // parts of the type (Admission.Parts) stops just past the limit and queues no more of the argument list than can matter. The
    // bound is on bytes allocated on the planner's thread by a SECOND plan of the root (the first is discarded and pays for the JIT
    // and the static state of a cold process). Measured, 20 fresh processes: the second plan allocates 83,528 bytes every time
    // (minimum, median and maximum alike; about 8 bytes an argument is the copy of the argument list that Roslyn makes, which
    // is why a smaller arity allocates less, 20,376 at 300 and 149,072 at 16,384). A planner that queues every argument
    // (the early exit of PushChildren removed) allocates 210,624 bytes, the stack growing to 8,192 entries. The bound is
    // between them: 1.8 times the warm number and 0.7 of the walking one. This pins what is queued (what allocates), not how many
    // arguments are enumerated: a loop that went on reading the arguments without queueing them would cost time and no bytes,
    // and no test-visible counter exists for it (none was added to the planner for a test).
    [Fact]
    public void Rejecting_a_very_wide_root_walks_a_bounded_number_of_its_arguments()
    {
        var (compilation, root) = WideRoot();
        var (result, error) = Bounded(token =>
        {
            _ = JsonLiteEmitter.Plan(compilation, new[] { root }, JsonLiteEmitOptions.Default, token);
            var before = GC.GetAllocatedBytesForCurrentThread();
            var plan = JsonLiteEmitter.Plan(compilation, new[] { root }, JsonLiteEmitOptions.Default, token);
            return (plan, allocated: GC.GetAllocatedBytesForCurrentThread() - before);
        });

        Assert.True(error is null, error?.ToString());
        Assert.Equal("JSONLITE001", Assert.Single(result.plan.Diagnostics).Id);
        Assert.True(result.allocated < WideRejectionBound,
            $"Rejecting the wide root allocated {result.allocated:N0} bytes (bound {WideRejectionBound:N0}).");
    }

    private const long WideRejectionBound = 150_000;
}
