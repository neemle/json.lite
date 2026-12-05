// Provenance: item JSON-4, pass FULL, round 4 (reviewer-proposed tests, placed unchanged; only their path is project layout).
using System;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Neemle.JsonLite.Emit;
using Xunit;

namespace Neemle.JsonLite.Tests;

public sealed partial class GeneratorTests
{
    [Fact]
    public void A_function_pointer_signature_is_counted_before_it_is_formatted()
    {
        const int levels = 17;
        var source = new StringBuilder();
        source.AppendLine("public sealed class Pair<A, B> { }");
        for (var i = 0; i < levels; i++)
            source.AppendLine(
                $"public class D{i}<T> : D{i + 1}<Pair<T, T>> {{ }}");

        source.AppendLine(
            $"public unsafe class D{levels}<T> " +
            "{ public delegate*<T, void> Value { get; set; } }");
        source.AppendLine("public sealed class Root : D0<int> { }");

        var compilation = Compile(source.ToString(), allowUnsafe: true);
        var root = Type(compilation, "Root");

        var (result, error) = Bounded(token =>
        {
            // Materialize the inherited property and signature before measuring.
            INamedTypeSymbol current = root;
            while (current.BaseType is { } next &&
                   next.SpecialType != SpecialType.System_Object)
                current = next;

            var property = current.GetMembers("Value")
                .OfType<IPropertySymbol>().Single();
            var pointer = (IFunctionPointerTypeSymbol)property.Type;
            _ = pointer.Signature.Parameters[0].Type;

            var before = GC.GetAllocatedBytesForCurrentThread();
            var plan = JsonLiteEmitter.Plan(
                compilation,
                new ITypeSymbol[] { root },
                JsonLiteEmitOptions.Default,
                token);
            return (plan, allocated:
                GC.GetAllocatedBytesForCurrentThread() - before);
        });

        Assert.True(error is null, error?.ToString());
        var diagnostic = Assert.Single(result.plan.Diagnostics);
        Assert.Equal("JSONLITE001", diagnostic.Id);
        Assert.Contains("more than 256 parts", diagnostic.GetMessage());
        Assert.True(result.allocated < 2_000_000,
            $"Planning allocated {result.allocated:N0} bytes after warm-up; " +
            "the function-pointer signature should not be formatted.");
    }

    [Fact]
    public void A_cycle_back_to_the_first_of_64_types_does_not_descend_again()
    {
        var source = new StringBuilder();
        for (var i = 0; i < 64; i++)
        {
            var next = (i + 1) % 64;
            source.AppendLine(
                $"public sealed class C{i} {{ public C{next}? Next {{ get; set; }} }}");
        }

        var plan = PlanBounded(Compile(source.ToString()), "C0");

        Assert.Empty(plan.Diagnostics);
        Assert.Contains("global::C0", plan.RegisteredTypes);
    }
}
