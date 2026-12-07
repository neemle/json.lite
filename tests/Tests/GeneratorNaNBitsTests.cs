// Provenance: reviewer-proposed test, item JSON-6, pass FULL, round 1.
using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Xunit;

namespace Neemle.JsonLite.Tests;

public sealed partial class GeneratorTests
{
    [Fact]
    public void Negative_nan_default_preserves_its_bits()
    {
        const string source = """
            [assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.C))]
            namespace App;

            public sealed class C
            {
                [Neemle.JsonLite.JsonLiteConstructor]
                public C(double p = -double.NaN) { P = p; }

                public double P { get; }
            }
            """;

        var run = Run(source);
        Assert.Null(run.Exception);
        Assert.Empty(run.Diagnostics);
        Assert.DoesNotContain(
            run.Output.GetDiagnostics(),
            diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);

        using var image = new MemoryStream();
        var emitted = run.Output.Emit(image);
        Assert.True(emitted.Success, string.Join("\n", emitted.Diagnostics));

        var context = new AssemblyLoadContext(null, isCollectible: true);
        try
        {
            image.Position = 0;
            var assembly = context.LoadFromStream(image);
            RuntimeHelpers.RunModuleConstructor(assembly.ManifestModule.ModuleHandle);

            var type = assembly.GetType("App.C")!;
            var expected = (double)type.GetConstructors().Single()
                .GetParameters().Single().DefaultValue!;
            var read = typeof(JsonCodec).GetMethod("Read")!.MakeGenericMethod(type);
            var instance = read.Invoke(null, new object[] { "{}" })!;
            var actual = (double)type.GetProperty("P")!.GetValue(instance)!;

            Assert.True(double.IsNaN(expected));
            Assert.Equal(
                BitConverter.DoubleToInt64Bits(expected),
                BitConverter.DoubleToInt64Bits(actual));
        }
        finally
        {
            context.Unload();
        }
    }
}
