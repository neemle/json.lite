// Provenance: item JSON-4, pass FULL, round 1 (a reviewer-proposed test, placed unchanged; only its path is project layout).
using Microsoft.CodeAnalysis;
using Neemle.JsonLite.Emit;
using Xunit;

namespace Neemle.JsonLite.Tests;

public sealed partial class GeneratorTests
{
    [Fact]
    public void A_limit_stops_processing_later_open_roots()
    {
        var compilation = Compile("""
            public sealed class Node<T>
            {
                public Node<System.Collections.Generic.List<T>>? Next { get; set; }
            }

            public sealed class Root
            {
                public Node<int>? Value { get; set; }
            }

            public sealed class Open<T> { }
            """);

        var root = (ITypeSymbol)Type(compilation, "Root");
        var open = compilation.GetTypeByMetadataName("Open`1")!;

        var (plan, error) = Bounded(token => JsonLiteEmitter.Plan(
            compilation,
            new[] { root, open },
            JsonLiteEmitOptions.Default,
            token));

        Assert.True(error is null, error?.ToString());
        var diagnostic = Assert.Single(plan!.Diagnostics);
        Assert.Equal("JSONLITE001", diagnostic.Id);
    }
}
