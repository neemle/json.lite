// Provenance: item JSON-4, pass FULL, round 2 (reviewer-proposed tests, placed unchanged; only their path is project layout).
using System.Linq;
using System.Text;
using Xunit;

namespace Neemle.JsonLite.Tests;

public sealed partial class GeneratorTests
{
    [Fact]
    public void A_limit_stops_processing_later_members_of_the_same_root()
    {
        var compilation = Compile("""
            public sealed class Node<T>
            {
                public Node<System.Collections.Generic.List<T>>? Next { get; set; }
            }

            public sealed class Root
            {
                public Node<int>? First { get; set; }
                public int Later { set { } }
            }
            """);

        var plan = PlanBounded(compilation, "Root");

        var diagnostic = Assert.Single(plan.Diagnostics);
        Assert.Equal("JSONLITE001", diagnostic.Id);
        Assert.Contains("expanding generic type", diagnostic.GetMessage());
    }

    [Fact]
    public void An_inherited_setter_type_is_bounded_before_it_is_formatted()
    {
        const int levels = 10;
        var source = new StringBuilder();
        source.AppendLine("public sealed class Pair<A, B> { }");
        for (var i = 0; i < levels; i++)
            source.AppendLine(
                $"public class D{i}<T> : D{i + 1}<Pair<T, T>> {{ }}");
        source.AppendLine(
            $"public class D{levels}<T> {{ public T Value {{ set {{ }} }} }}");
        source.AppendLine("public sealed class Root : D0<int> { }");

        var compilation = Compile(source.ToString());
        var plan = PlanBounded(compilation, "Root");

        Assert.NotEmpty(plan.Diagnostics);
        Assert.All(plan.Diagnostics, diagnostic =>
            Assert.True(diagnostic.GetMessage().Length < 512,
                "A diagnostic formatted an exponentially expanded inherited type."));
    }
}
