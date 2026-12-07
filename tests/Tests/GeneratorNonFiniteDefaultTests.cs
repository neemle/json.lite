using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Xunit;

namespace Neemle.JsonLite.Tests;

// The default of an optional float or double constructor parameter (JSON-6) is written into the generated reader as a C#
// literal. NaN and the infinities have no literal (they are float.NaN and so on), and -0.0 and a negative finite value must
// keep their sign. Each case is run through the generator, compiled, loaded, and the constructor is made to receive its
// default (the member is absent from the input, or ignored): the bits it received are compared with the bits the source
// declared.
public sealed partial class GeneratorTests
{
    private enum Binding { Serialized, Always, WhenWritingDefault }

    private enum Reach { Get, Set, Init }

    public static IEnumerable<object[]> NonFiniteDefaults() =>
        from type in new[] { "float", "double", "float?", "double?" }
        from kind in new[] { "NaN", "PositiveInfinity", "NegativeInfinity", "NegativeZero", "NegativeOne", "MinValue" }
        from ignored in new[] { false, true }
        select new object[] { type, kind, ignored };

    [Theory]
    [MemberData(nameof(NonFiniteDefaults))]
    public void A_non_finite_or_negative_zero_default_reaches_the_constructor(string type, string kind, bool ignored)
    {
        var problem = DefaultProblem(type, kind, ignored ? Binding.Always : Binding.Serialized, Reach.Get);
        Assert.True(problem is null, problem);
    }

    // The boxed-default question of the LIGHT pass: an `object` parameter can default to null only (CS1763), so no formatted
    // numeric default is ever boxed into an object by the planner and its original type cannot be lost.
    [Fact]
    public void An_object_parameter_cannot_default_to_a_boxed_number()
    {
        var run = Run("[assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.C))]\nnamespace App; public sealed class C { "
            + "[Neemle.JsonLite.JsonLiteConstructor] public C(object p = 1L) { P = p; } [Neemle.JsonLite.JsonLiteIgnore] public object P { get; } }");
        Assert.Null(run.Exception);
        Assert.Contains(run.Output.GetDiagnostics(), d => d.Id == "CS1763");
    }

    private static string DefaultExpression(string type, string kind)
    {
        var keyword = type.TrimEnd('?');
        return kind switch
        {
            "NegativeZero" => keyword == "float" ? "-0.0f" : "-0.0",
            "One" => keyword == "float" ? "1.5f" : "1.5",
            "NegativeOne" => keyword == "float" ? "-1.5f" : "-1.5",
            _ => keyword + "." + kind,
        };
    }

    private static double DefaultExpected(string type, string kind)
    {
        var single = type.TrimEnd('?') == "float";
        return kind switch
        {
            "NaN" => double.NaN,
            "PositiveInfinity" => double.PositiveInfinity,
            "NegativeInfinity" => double.NegativeInfinity,
            "NegativeZero" => -0.0,
            "One" => 1.5,
            "NegativeOne" => -1.5,
            "MaxValue" => single ? float.MaxValue : double.MaxValue,
            "MinValue" => single ? float.MinValue : double.MinValue,
            _ => single ? float.Epsilon : double.Epsilon,
        };
    }

    private static string DefaultSource(string type, string kind, Binding binding, Reach reach)
    {
        var attribute = binding switch
        {
            Binding.Always => "[Neemle.JsonLite.JsonLiteIgnore] ",
            Binding.WhenWritingDefault => "[Neemle.JsonLite.JsonLiteIgnore(Neemle.JsonLite.JsonLiteIgnoreCondition.WhenWritingDefault)] ",
            _ => "",
        };
        var accessors = reach switch { Reach.Set => "{ get; set; }", Reach.Init => "{ get; init; }", _ => "{ get; }" };
        return "[assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.C))]\nnamespace App;\n"
            + "public sealed class C { "
            + $"[Neemle.JsonLite.JsonLiteConstructor] public C({type} p = {DefaultExpression(type, kind)}, int n = 0) {{ P = p; N = n; }} "
            + $"{attribute}public {type} P {accessors} public int N {{ get; }} }}";
    }

    // The problem found with the generated code of one case, or null when the constructor receives the declared default.
    private static string? DefaultProblem(string type, string kind, Binding binding, Reach reach)
    {
        var source = DefaultSource(type, kind, binding, reach);
        var run = Run(source);
        var label = $"{type} p = {DefaultExpression(type, kind)} ({binding}, {reach})";
        if (run.Exception is not null) return $"{label}: the generator threw {run.Exception.GetType().Name}: {run.Exception.Message}";
        if (run.Diagnostics.Length > 0) return $"{label}: the generator reported {string.Join(" | ", run.Diagnostics)}";
        if (run.Output.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error)) return $"{label}: the generated code does not compile:\n{Errors(run)}";
        if (BoundConstructor(run, "App.C") is not { Parameters.Length: 2 }) return $"{label}: the object creation binds to no two-parameter constructor\n{run.Text}";
        return DefaultRuntimeProblem(run, label, type, DefaultExpected(type, kind), binding != Binding.Always);
    }

    // Loads the generated code and reads input without p (the constructor gets its default) and with p (a serialized member
    // is read, an ignored one still gets the default).
    private static string? DefaultRuntimeProblem(RunResult run, string label, string type, double expected, bool serialized)
    {
        using var image = new MemoryStream();
        if (!run.Output.Emit(image).Success) return $"{label}: the output does not emit";
        var context = new AssemblyLoadContext(null, isCollectible: true);
        try
        {
            image.Position = 0;
            var assembly = context.LoadFromStream(image);
            RuntimeHelpers.RunModuleConstructor(assembly.ManifestModule.ModuleHandle);
            var c = assembly.GetType("App.C")!;
            var read = typeof(JsonCodec).GetMethod("Read")!.MakeGenericMethod(c);
            var property = c.GetProperty("P", BindingFlags.Public | BindingFlags.Instance)!;
            foreach (var (json, wanted) in new[] { ("{\"n\":1}", expected), ("{\"n\":1,\"p\":2}", serialized ? 2.0 : expected) })
            {
                var received = Convert.ToDouble(property.GetValue(read.Invoke(null, new object[] { json })), System.Globalization.CultureInfo.InvariantCulture);
                var same = double.IsNaN(wanted) ? double.IsNaN(received) : BitConverter.DoubleToInt64Bits(received) == BitConverter.DoubleToInt64Bits(wanted);
                if (!same) return $"{label}: reading {json} left P as {received.ToString("R", System.Globalization.CultureInfo.InvariantCulture)} ({BitConverter.DoubleToInt64Bits(received):X}), expected {wanted.ToString("R", System.Globalization.CultureInfo.InvariantCulture)} ({BitConverter.DoubleToInt64Bits(wanted):X})";
            }
            return null;
        }
        finally
        {
            context.Unload();
        }
    }
}
