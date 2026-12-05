using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Neemle.JsonLite.Emit;

namespace Neemle.JsonLite.Tests;

// The tests of the planner's budget count the bytes the planner allocates on its thread (GC.GetAllocatedBytesForCurrentThread)
// and compare them with a bound a few times above what a correct planner needs and orders of magnitude below what an
// unbounded one allocates. The first plan of a process also allocates for the JIT and for static state that the planner and
// Roslyn build once, and how much of that falls into the measured test depends on which test runs first (a hosted runner
// orders and times tests differently from a developer machine): measured, the first test of a cold process allocated 157,184
// bytes against a bound of 100,000 (the same test passes in a suite run, where other tests had warmed the process). So the planner is run once, on a plan that reaches both
// the codec path and the limit path, before any test runs. The warm-up uses its own compilation and measures nothing, so it
// hides none of the work a test measures (the symbols of the type under test are created by that test, not here).
public sealed partial class GeneratorTests
{
    [ModuleInitializer]
    internal static void WarmUpThePlanner()
    {
        const string source = """
            public sealed class Warm { public int A { get; set; } public System.Collections.Generic.List<Warm>? B { get; set; } }
            public sealed class Expanding<T> { public Expanding<System.Collections.Generic.List<T>>? Next { get; set; } public T? V { get; set; } }
            public sealed class Holder { public Expanding<int>? E { get; set; } }
            """;
        var compilation = Compile(source);
        var roots = new ITypeSymbol[] { compilation.GetTypeByMetadataName("Warm")! };
        _ = JsonLiteEmitter.Plan(compilation, roots, JsonLiteEmitOptions.Default, CancellationToken.None);
        roots = new ITypeSymbol[] { compilation.GetTypeByMetadataName("Holder")! };
        _ = JsonLiteEmitter.Plan(compilation, roots, JsonLiteEmitOptions.Default, CancellationToken.None);
    }
}
