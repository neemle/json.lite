// Provenance: item JSON-4 (rebuilt on bug/JSON-2-slot-policy), pass FULL, round 1 (a reviewer-proposed test, placed unchanged; only its path is project layout). Later change for hosted CI: its wall-clock guard is the shared FanGuard instead of the literal 8 seconds (nothing it asserts changed).
using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Xunit;

namespace Neemle.JsonLite.Tests;

public sealed partial class GeneratorTests
{
    [Fact]
    public void Enum_codec_variants_do_not_count_as_distinct_closed_types()
    {
        const int classes = 8190;
        var source = ManyClasses(classes).Replace(
            "public sealed class C0 { public int A { get; set; } }",
            """
            public sealed class C0
            {
                public int A { get; set; }
                public Tone Number { get; set; }
                [Neemle.JsonLite.JsonLiteStringEnum]
                public Tone Name { get; set; }
            }
            """) + "\npublic enum Tone { A, B }\n";

        var compilation = Compile(source);
        var roots = Enumerable.Range(0, classes)
            .Select(i => (ITypeSymbol)Type(compilation, "C" + i));

        var (plan, allocated, elapsed) =
            PlanSymbols(compilation, FanGuard, roots);

        // 8,190 classes + int + Tone = 8,192 distinct closed types.
        // Tone needs two codec shapes, but remains one closed type.
        Assert.Empty(plan.Diagnostics);
        Assert.Equal(8193, plan.Types.Length);
        Assert.True(allocated < 512L * 1024 * 1024,
            $"Planning allocated {allocated:N0} bytes in {elapsed}.");
    }
}
