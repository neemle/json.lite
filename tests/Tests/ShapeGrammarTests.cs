using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Xunit;

namespace Neemle.JsonLite.Tests;

// The shape grammar of a type's members and constructors, enumerated (JSON-2). Every combination of the axes below is
// written as C# source, run through the generator in memory and held to the same four properties, so a defect in how a
// neighbouring combination is planned is found by the enumeration and not by the next review round:
//   1. the generator does not throw;
//   2. it reports a JSONLITE error, or the output compiles (a source that does not compile by itself is not a case);
//   3. a member the slot policy leaves out is in neither the name table nor the property-name write, and one it keeps is in both;
//   4. the constructor the emitted object creation binds to is the one the planner chose;
//   5. run, the codec reads the member only when it is serialized and settable (or bound), and writes it only when it is kept.
public sealed partial class GeneratorTests
{
    private enum Declaration { Plain, Override, Hiding }

    // Where the ignore attribute sits: on the derived declaration, on the base one, or both (an Always on the base declaration
    // and a Never on the derived one).
    private enum Site { Derived, Base, Both }

    private enum Ignoring { None, Always, WhenWritingNull, WhenWritingDefault, Never }

    private enum Required { None, Property, Field, InternalField }

    private enum Accessor { Set, Init, Get }

    private enum Ctor { None, Bound, BoundNull, BoundValue, SetsRequired }

    private enum Overloads { None, Distinct, Convertible }

    private sealed record Grammar(Declaration Declaration, Site Site, Ignoring Ignoring, Required Required, Accessor Accessor, Ctor Ctor, Overloads Overloads)
    {
        // What the slot policy decides for the member P: the ignore attribute of the most derived declaration that has one
        // wins; a hiding member starts a slot of its own, so the declaration it hides has none to give.
        public Ignoring Effective => (Declaration, Site) switch
        {
            (_, Site.Both) => Ignoring.Never,
            (Declaration.Hiding, Site.Base) => Ignoring.None,
            _ => Ignoring,
        };

        public override string ToString() => $"{Declaration}/{Site}/{Ignoring}/{Required}/{Accessor}/{Ctor}/{Overloads}";
    }

    private static IEnumerable<Grammar> Grammars()
    {
        foreach (var declaration in Enum.GetValues<Declaration>())
        foreach (var site in Enum.GetValues<Site>())
        foreach (var ignoring in Enum.GetValues<Ignoring>())
        {
            // An ignore attribute on the base declaration needs a base declaration, and means nothing without an attribute.
            if (site == Site.Base && (declaration == Declaration.Plain || ignoring == Ignoring.None)) continue;
            if (site == Site.Both && (declaration == Declaration.Plain || ignoring != Ignoring.Never)) continue;
            foreach (var required in Enum.GetValues<Required>())
            foreach (var accessor in Enum.GetValues<Accessor>())
            foreach (var ctor in Enum.GetValues<Ctor>())
            foreach (var overloads in Enum.GetValues<Overloads>())
                yield return new Grammar(declaration, site, ignoring, required, accessor, ctor, overloads);
        }
    }

    private static string Attribute(Ignoring ignoring) => ignoring switch
    {
        Ignoring.Always => "[Neemle.JsonLite.JsonLiteIgnore] ",
        Ignoring.WhenWritingNull => "[Neemle.JsonLite.JsonLiteIgnore(Neemle.JsonLite.JsonLiteIgnoreCondition.WhenWritingNull)] ",
        Ignoring.WhenWritingDefault => "[Neemle.JsonLite.JsonLiteIgnore(Neemle.JsonLite.JsonLiteIgnoreCondition.WhenWritingDefault)] ",
        Ignoring.Never => "[Neemle.JsonLite.JsonLiteIgnore(Neemle.JsonLite.JsonLiteIgnoreCondition.Never)] ",
        _ => "",
    };

    private static string Source(Grammar g)
    {
        var accessors = g.Accessor switch { Accessor.Set => "{ get; set; }", Accessor.Init => "{ get; init; }", _ => "{ get; }" };
        var required = g.Required == Required.Property ? "required " : "";
        var baseAttribute = g.Site switch { Site.Base => Attribute(g.Ignoring), Site.Both => Attribute(Ignoring.Always), _ => "" };
        var derivedAttribute = g.Site switch { Site.Derived => Attribute(g.Ignoring), Site.Both => Attribute(Ignoring.Never), _ => "" };
        var (baseMember, derivedMember) = g.Declaration switch
        {
            Declaration.Plain => ("", $"{derivedAttribute}public {required}int? P {accessors}"),
            Declaration.Override => ($"{baseAttribute}public virtual {required}int? P {accessors}", $"{derivedAttribute}public override {required}int? P {accessors}"),
            _ => ($"{baseAttribute}public int? P {accessors}", $"{derivedAttribute}public new {required}int? P {accessors}"),
        };
        var constructor = g.Ctor switch
        {
            Ctor.Bound => "[Neemle.JsonLite.JsonLiteConstructor] public C(int? p) { P = p; }",
            Ctor.BoundNull => "[Neemle.JsonLite.JsonLiteConstructor] public C(int? p = null) { P = p; }",
            Ctor.BoundValue => "[Neemle.JsonLite.JsonLiteConstructor] public C(int? p = 5) { P = p; }",
            Ctor.SetsRequired => "[System.Diagnostics.CodeAnalysis.SetsRequiredMembers] public C() { }",
            _ => "",
        };
        var overload = g.Overloads switch
        {
            Overloads.Distinct => "public C(long other) { }",
            Overloads.Convertible => "public C(int p) { }",
            _ => "",
        };
        var extra = g.Required switch
        {
            Required.Field => "public required int F;",
            Required.InternalField => "internal required int F;",
            _ => "",
        };
        var visibility = g.Required == Required.InternalField ? "internal" : "public";
        return "[assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.C))]\nnamespace App;\n"
            + $"{visibility} class Base {{ public int B {{ get; set; }} {baseMember} }}\n"
            + $"{visibility} sealed class C : Base {{ {constructor} {overload} {derivedMember} {extra} }}";
    }

    // The constructor the planner chooses for a case: the marked one, else the parameterless one; null when there is none.
    private static IMethodSymbol? Chosen(Compilation compilation, Grammar g) =>
        compilation.GetTypeByMetadataName("App.C")!.InstanceConstructors.SingleOrDefault(c => g.Ctor switch
        {
            Ctor.Bound or Ctor.BoundNull or Ctor.BoundValue => c.Parameters.Length == 1 && c.Parameters[0].Name == "p"
                && c.Parameters[0].Type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T,
            _ => c.Parameters.Length == 0,
        });

    [Fact]
    public void Every_combination_of_declaration_ignore_required_accessor_constructor_and_overload_is_planned_soundly()
    {
        var failures = new ConcurrentBag<string>();
        var cases = 0;
        var invalid = 0;
        var reported = 0;
        var compiled = 0;
        Parallel.ForEach(Grammars(), g =>
        {
            Interlocked.Increment(ref cases);
            var source = Source(g);
            var run = Run(source);
            if (run.Exception is not null) { failures.Add($"{g}: the generator threw {run.Exception.GetType().Name}: {run.Exception.Message}"); return; }
            var inputTree = run.Output.SyntaxTrees.First();
            var errors = run.Output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
            if (errors.Any(d => d.Location.SourceTree == inputTree)) { Interlocked.Increment(ref invalid); return; }
            var reportedByPlanner = run.Diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error && d.Id.StartsWith("JSONLITE", StringComparison.Ordinal));
            // Only a type whose one constructor is not the marked one is refused: its parameter binds to no property, or to P
            // with another type; a parameter of an ignored P binds to the ignored member and gets a default.
            var expectedReport = g.Ctor == Ctor.None
                && (g.Overloads == Overloads.Distinct || g.Overloads == Overloads.Convertible && g.Effective != Ignoring.Always);
            if (reportedByPlanner != expectedReport)
            {
                failures.Add($"{g}: JSONLITE reported {reportedByPlanner}, expected {expectedReport}: {string.Join(" | ", run.Diagnostics)}\n{source}");
                return;
            }
            if (reportedByPlanner)
            {
                Interlocked.Increment(ref reported);
                return;
            }
            if (errors.Count > 0) { failures.Add($"{g}: the generated code does not compile: {errors[0]}\n{source}"); return; }
            Interlocked.Increment(ref compiled);
            var names = Regex.Match(run.Text, "JsonLiteNames\\(([^;]*)\\);", RegexOptions.Singleline).Groups[1].Value;
            var excluded = g.Effective == Ignoring.Always;
            if (excluded != !names.Contains("\"p\"", StringComparison.Ordinal) || excluded != !run.Text.Replace(" ", "").Contains("WritePropertyName(\"p\")", StringComparison.Ordinal))
                failures.Add($"{g}: P should be {(excluded ? "absent from" : "in")} the name table and the write\n{source}\n{run.Text}");
            var chosen = Chosen(run.Output, g);
            var bound = BoundConstructor(run, "App.C");
            if (chosen is not null && !SymbolEqualityComparer.Default.Equals(chosen, bound))
                failures.Add($"{g}: the object creation binds to {bound?.ToDisplayString() ?? "no constructor"}, the planner chose {chosen.ToDisplayString()}\n{run.Text}");
            if (RuntimeProblem(run, g, excluded) is { } problem) failures.Add($"{g}: {problem}\n{source}");
        });
        Assert.True(failures.IsEmpty, string.Join("\n----\n", failures.Take(5)) + $"\n{failures.Count} failures in {cases} cases");
        // The enumeration must reach all three outcomes, or it checks nothing.
        Assert.True(compiled > 500 && reported > 20 && invalid > 20, $"cases {cases}, compiled {compiled}, reported {reported}, invalid sources {invalid}");
    }

    // Loads the generated code and runs it: input with P is read into P only when P is kept and can be set, and the object is
    // written with P only when P is kept and, under a null or default condition, not null.
    private static string? RuntimeProblem(RunResult run, Grammar g, bool excluded)
    {
        using var image = new MemoryStream();
        if (!run.Output.Emit(image).Success) return "the output does not emit";
        var context = new AssemblyLoadContext(null, isCollectible: true);
        try
        {
            image.Position = 0;
            var assembly = context.LoadFromStream(image);
            RuntimeHelpers.RunModuleConstructor(assembly.ManifestModule.ModuleHandle);
            var type = assembly.GetType("App.C")!;
            var read = typeof(JsonCodec).GetMethod("Read")!.MakeGenericMethod(type);
            var write = typeof(JsonCodec).GetMethod("Write")!.MakeGenericMethod(type);
            var value = read.Invoke(null, new object[] { "{\"b\":1,\"p\":7}" })!;
            var p = type.GetProperty("P", BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)!.GetValue(value);
            var bound = g.Ctor is Ctor.Bound or Ctor.BoundNull or Ctor.BoundValue;
            var settable = !excluded && (g.Accessor != Accessor.Get || bound);
            if (settable != Equals(p, 7)) return $"P is {p ?? "null"} after reading 7; it should {(settable ? "" : "not ")}have been read";
            var json = (string)write.Invoke(null, new[] { value })!;
            var conditional = g.Effective is Ignoring.WhenWritingNull or Ignoring.WhenWritingDefault;
            var written = !excluded && !(conditional && p is null);
            if (json.Contains("\"p\":", StringComparison.Ordinal) != written) return $"the object was written as {json}; P should {(written ? "" : "not ")}be in it";
            return json.Contains("\"b\":1", StringComparison.Ordinal) ? null : $"B is missing from {json}";
        }
        finally
        {
            context.Unload();
        }
    }

    // JSON-5: the attribute axis. For every attribute kind (name, required, string enum, converter), every combination of what
    // the three declarations of a chain carry, an overriding or a hiding leaf, and an attribute of another kind beside it,
    // the codec json.lite generates compiles and, loaded, writes and reads as the policy says: the most derived declaration of
    // the slot that carries an attribute of the kind decides, and a hiding member inherits nothing.
    [Fact]
    public void Every_combination_of_attribute_kind_declaration_chain_and_hiding_leaf_is_planned_by_the_most_derived_declaration()
    {
        var failures = new ConcurrentBag<string>();
        var cases = 0;
        var reported = 0;
        Parallel.ForEach(AttributeAxes(), axis =>
        {
            Interlocked.Increment(ref cases);
            var run = Run(axis.Source());
            if (run.Exception is not null) { failures.Add($"{axis}: the generator threw {run.Exception.GetType().Name}: {run.Exception.Message}"); return; }
            var ids = run.Diagnostics.Select(d => d.Id).ToList();
            if (axis.ExpectedReport)
            {
                Interlocked.Increment(ref reported);
                if (!ids.SequenceEqual(new[] { "JSONLITE004" })) failures.Add($"{axis}: expected one JSONLITE004, got {string.Join(",", ids)}\n{axis.Source()}");
                return;
            }
            var errors = run.Output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
            if (ids.Count > 0 || errors.Count > 0) { failures.Add($"{axis}: diagnostics {string.Join(",", ids)} errors {string.Join("; ", errors)}\n{axis.Source()}"); return; }
            var wire = OnTheWire(run, "App.Leaf", "{}");
            var expected = $"{{\"{axis.ExpectedName}\":{(axis.ExpectedText ? "\"A\"" : "0")}}}";
            if (wire.Json != expected) failures.Add($"{axis}: wrote {wire.Json}, expected {expected}\n{axis.Source()}");
            if (wire.ReadFailure != (axis.ExpectedRequired ? "JsonLiteException" : null)) failures.Add($"{axis}: reading {{}} failed with {wire.ReadFailure ?? "nothing"}, required should be {axis.ExpectedRequired}");
        });
        Assert.True(failures.IsEmpty, string.Join("\n----\n", failures.Take(5)) + $"\n{failures.Count} failures in {cases} cases");
        Assert.True(cases == AttributeAxes().Count() && cases == 356 && reported == 44, $"cases {cases}, reported {reported}");
    }

    // The defaults axis (JSON-6): the default of an optional float or double constructor parameter x its value x what the
    // bound member is (serialized, ignored, ignored when default) x its accessor. Every combination is valid and supported, so
    // none may be reported or skipped: each must compile without a diagnostic and hand the constructor its declared default.
    [Fact]
    public void Every_combination_of_floating_default_value_binding_and_accessor_reaches_the_constructor()
    {
        var failures = new ConcurrentBag<string>();
        var cases = (from type in new[] { "float", "double", "float?", "double?" }
                     from kind in new[] { "NaN", "PositiveInfinity", "NegativeInfinity", "NegativeZero", "One", "NegativeOne", "MaxValue", "MinValue", "Epsilon" }
                     from binding in Enum.GetValues<Binding>()
                     from reach in Enum.GetValues<Reach>()
                     select (type, kind, binding, reach)).ToList();
        var exercised = 0;
        Parallel.ForEach(cases, c =>
        {
            Interlocked.Increment(ref exercised);
            if (DefaultProblem(c.type, c.kind, c.binding, c.reach) is { } problem) failures.Add(problem);
        });
        Assert.True(failures.IsEmpty, string.Join("\n----\n", failures.Take(5)) + $"\n{failures.Count} failures in {cases.Count} cases");
        Assert.Equal(4 * 9 * 3 * 3, cases.Count);
        Assert.Equal(cases.Count, exercised);
    }
}
