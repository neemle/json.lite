// Provenance: item JSON-4 (rebuilt on bug/JSON-2-slot-policy), pass FULL, round 3 (a reviewer-proposed test, placed unchanged; only its path is project layout).
using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Neemle.JsonLite.Emit;
using Xunit;

namespace Neemle.JsonLite.Tests;

public sealed partial class GeneratorTests
{
    [Fact]
    public void Rejected_nested_type_does_not_format_a_wide_containing_definition()
    {
        const int arity = 8192;
        var source = ManyParameters(arity).Replace(
            "{ }",
            "{ public sealed class Inner { } }");

        var compilation = Compile(source);
        var definition = Type(compilation, "Many" + arity + "`" + arity);
        var integer = compilation.GetSpecialType(SpecialType.System_Int32);
        var outer = definition.Construct(
            Enumerable.Repeat((ITypeSymbol)integer, arity).ToArray());
        var root = outer.GetTypeMembers("Inner").Single();

        // Exclude lazy construction of the outer argument list from the measurement.
        _ = outer.TypeArguments.Length;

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
            $"Rejecting the nested root allocated {result.allocated:N0} bytes.");
    }
}
