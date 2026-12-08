// Provenance: item JSON-4 (rebuilt on bug/JSON-2-slot-policy), pass FULL, round 2 (a reviewer-proposed test, placed unchanged; only its
// path is project layout). In item JSON-7 the part of it that asserted the COST (an allocation bound of 100,000 bytes, which also
// paid for the JIT and the static state of a cold process and failed once in a loaded run) was replaced by a count of the type
// arguments read, in OperationCountTests (Counting_the_parts_of_a_very_wide_type_reads_just_past_the_limit_of_its_arguments); what
// is left asserts the RESULT of rejecting a root of 8,192 type arguments.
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
}
