// Provenance: item JSON-4, pass FULL, round 3 (a reviewer-proposed test, placed unchanged; only its path is project layout).
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Neemle.JsonLite.Emit;
using Xunit;

namespace Neemle.JsonLite.Tests;

public sealed partial class GeneratorTests
{
    [Fact]
    public void The_part_limit_does_not_format_an_exponentially_expanded_inherited_type()
    {
        const int levels = 17;
        var source = new StringBuilder();
        source.AppendLine("public sealed class Pair<A, B> { }");
        for (var i = 0; i < levels; i++)
            source.AppendLine(
                $"public class D{i}<T> : D{i + 1}<Pair<T, T>> {{ }}");
        source.AppendLine(
            $"public class D{levels}<T> {{ public T Value {{ set {{ }} }} }}");
        source.AppendLine("public sealed class Root : D0<int> { }");

        var compilation = Compile(source.ToString());
        var root = Type(compilation, "Root");

        var (result, error) = Bounded(token =>
        {
            // Materialize the substituted property before measuring the planner.
            // This keeps lazy Roslyn symbol construction out of the allocation
            // measurement; the resulting finite type has over 250,000 parts.
            INamedTypeSymbol current = root;
            while (current.BaseType is { } next &&
                   next.SpecialType != SpecialType.System_Object)
                current = next;
            _ = current.GetMembers("Value").OfType<IPropertySymbol>().Single().Type;

            var before = System.GC.GetAllocatedBytesForCurrentThread();
            var plan = JsonLiteEmitter.Plan(
                compilation,
                new ITypeSymbol[] { root },
                JsonLiteEmitOptions.Default,
                token);
            var allocated = System.GC.GetAllocatedBytesForCurrentThread() - before;
            return (plan, allocated);
        });

        Assert.True(error is null, error?.ToString());
        Assert.Contains(result.plan.Diagnostics, d => d.Id == "JSONLITE001");
        Assert.True(result.allocated < 2_000_000,
            $"Planning allocated {result.allocated:N0} bytes after symbol warm-up; " +
            "the oversized type should not be formatted.");
    }
}
