// Provenance: item JSON-4 (rebuilt on bug/JSON-2-slot-policy), pass FULL, round 2 (a reviewer-proposed test, placed unchanged; only its path is project layout).
using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Neemle.JsonLite.Emit;
using Xunit;

namespace Neemle.JsonLite.Tests;

public sealed partial class GeneratorTests
{
    [Fact]
    public void A_very_wide_root_is_rejected_without_processing_its_whole_arity()
    {
        const int arity = 8192;
        var compilation = Compile(ManyParameters(arity));
        var definition = Type(compilation, "Many" + arity + "`" + arity);
        var integer = compilation.GetSpecialType(SpecialType.System_Int32);
        var root = definition.Construct(
            Enumerable.Repeat((ITypeSymbol)integer, arity).ToArray());

        // Materialize the argument list before measuring planner allocations.
        _ = root.TypeArguments.Length;

        var (result, error) = Bounded(token =>
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            var plan = JsonLiteEmitter.Plan(
                compilation,
                new ITypeSymbol[] { root },
                JsonLiteEmitOptions.Default,
                token);
            return (plan, allocated: GC.GetAllocatedBytesForCurrentThread() - before);
        });

        Assert.True(error is null, error?.ToString());
        var diagnostic = Assert.Single(result.plan.Diagnostics);
        Assert.Equal("JSONLITE001", diagnostic.Id);
        Assert.Contains("more than 256 parts", diagnostic.GetMessage());
        Assert.Empty(result.plan.Types);
        Assert.Empty(result.plan.RegisteredTypes);
        Assert.True(result.allocated < 100_000,
            $"Rejecting the wide root allocated {result.allocated:N0} bytes.");
    }
}
