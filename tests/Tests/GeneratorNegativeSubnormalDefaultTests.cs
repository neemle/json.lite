// Provenance: reviewer-proposed test, item JSON-6, pass FULL, round 1 (the pass over the negative finite defaults).
using Microsoft.CodeAnalysis;
using Xunit;

namespace Neemle.JsonLite.Tests;

public sealed partial class GeneratorTests
{
    [Theory]
    [InlineData("float")]
    [InlineData("float?")]
    [InlineData("double")]
    [InlineData("double?")]
    public void Negative_subnormal_default_reaches_the_constructor(string type)
    {
        var single = type.TrimEnd('?') == "float";
        var expression = single ? "-float.Epsilon" : "-double.Epsilon";
        var expected = single ? (double)-float.Epsilon : -double.Epsilon;
        var source =
            "[assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.C))]\n" +
            "namespace App;\n" +
            "public sealed class C { " +
            $"[Neemle.JsonLite.JsonLiteConstructor] public C({type} p = {expression}, int n = 0) {{ P = p; N = n; }} " +
            $"public {type} P {{ get; }} public int N {{ get; }} }}";

        var run = Run(source);
        Assert.Null(run.Exception);
        Assert.Empty(run.Diagnostics);
        Assert.DoesNotContain(run.Output.GetDiagnostics(), d => d.Severity == DiagnosticSeverity.Error);
        Assert.Null(DefaultRuntimeProblem(run, type + " negative epsilon", type, expected, true));
    }
}
