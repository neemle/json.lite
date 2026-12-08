using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Xunit;

namespace Neemle.JsonLite.Tests;

// JSON-7, found by QA: the indexes that replaced the per-slot and per-parameter scans each have a rule the scans had, and three of
// them were not pinned by any test (a mutant of each passed the whole suite and changed what is generated): the hiding walk goes on
// after the first hiding member of a type, the member index of the constructor binding is case-sensitive, and so is the set of
// names the object initializer already sets. These plan or generate the shapes where each matters, and read and write through
// the generated codec. All of them pass on main's code (the behavior did not change).
public sealed partial class GeneratorTests
{
    [Fact]
    public void Two_hiding_members_of_one_type_hide_both_of_their_names()
    {
        // P and Q are each hidden by a public field of the most derived type; the walk of that type must not stop at P.
        var names = SerializedNames("public class Base { public int P { get; set; } public int Q { get; set; } public int R { get; set; } }\n"
            + "public sealed class Leaf : Base { public new int P; public new int Q; }", "Leaf");
        Assert.Equal(new[] { "R" }, names);
    }

    [Fact]
    public void Two_hiding_members_of_different_accessibility_in_one_type_hide_both_of_their_names()
    {
        var names = SerializedNames("public class Base { public int P { get; set; } public int Q { get; set; } public int R { get; set; } }\n"
            + "public sealed class Leaf : Base { protected internal new int P; internal new int Q; }", "Leaf");
        Assert.Equal(new[] { "R" }, names);
    }

    [Fact]
    public void A_private_member_of_the_same_name_does_not_hide_a_base_property()
    {
        // Provenance: proposed by the FULL pass (round 2) of this item. The generated code cannot reach a private member, so it binds the property.
        var names = SerializedNames("public class Base { public int P { get; set; } }\n"
            + "public sealed class Leaf : Base { private new int P; }", "Leaf");
        Assert.Equal(new[] { "P" }, names);
    }

    // The generated codecs of a source, loaded and used: the diagnostics and the compile errors of the generated code are asserted
    // to be none, so a wrong binding or a missing required member shows as a failure here and not as a compile error elsewhere.
    private static void WithGeneratedCodec(string source, Action<Assembly> use)
    {
        var run = Run(source);
        Assert.Null(run.Exception);
        Assert.Empty(run.Diagnostics);
        var problems = run.Output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
        Assert.True(problems.Count == 0, string.Join("\n", problems) + "\n" + run.Text);
        using var image = new MemoryStream();
        var emitted = run.Output.Emit(image);
        Assert.True(emitted.Success, string.Join("\n", emitted.Diagnostics));
        var context = new AssemblyLoadContext(null, isCollectible: true);
        try
        {
            image.Position = 0;
            var assembly = context.LoadFromStream(image);
            RuntimeHelpers.RunModuleConstructor(assembly.ManifestModule.ModuleHandle);
            use(assembly);
        }
        finally
        {
            context.Unload();
        }
    }

    private static object Read(Assembly assembly, string typeName, string json) =>
        typeof(JsonCodec).GetMethod("Read")!.MakeGenericMethod(assembly.GetType(typeName)!).Invoke(null, new object[] { json })!;

    private static string Write(Assembly assembly, string typeName, object value) =>
        (string)typeof(JsonCodec).GetMethod("Write")!.MakeGenericMethod(assembly.GetType(typeName)!).Invoke(null, new[] { value })!;

    [Theory]
    [InlineData("int")]
    [InlineData("string")]
    public void A_parameter_binds_to_the_serialized_property_when_a_hidden_property_differs_from_it_only_in_case(string hiddenType)
    {
        // Base.value is hidden by the field of Root and is not serialized. The member index holds the serialized Value only, and a
        // case-insensitive index would make the hidden slot bindable too (an ambiguity, or a false type mismatch when it is typed
        // differently).
        var source = $$"""
            [assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.Root))]
            namespace App;
            public class Base { public {{hiddenType}} value { get; set; } = default!; }
            public sealed class Root : Base
            {
                public Root(int VALUE) { Value = VALUE; }
                public int Value { get; }
                public new {{hiddenType}} value = default!;
            }
            """;
        WithGeneratedCodec(source, assembly =>
        {
            var read = Read(assembly, "App.Root", "{\"value\":7}");
            Assert.Equal(7, (int)assembly.GetType("App.Root")!.GetProperty("Value")!.GetValue(read)!);
            Assert.Equal("{\"value\":7}", Write(assembly, "App.Root", read));
        });
    }

    [Fact]
    public void A_required_member_that_differs_only_in_case_from_a_serialized_one_is_still_set_by_the_initializer()
    {
        // `value` is required and ignored, `Value` is required and serialized: the initializer sets Value from the reader and value to
        // its default. A set of the names already initialized that ignored case would take `value` for set and the generated code
        // would not compile (CS9035).
        const string source = """
            [assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.Root))]
            namespace App;
            public sealed class Root
            {
                public required int Value { get; set; }
                [Neemle.JsonLite.JsonLiteIgnore]
                public required int value { get; set; }
            }
            """;
        WithGeneratedCodec(source, assembly =>
        {
            var read = Read(assembly, "App.Root", "{\"value\":3}");
            var type = assembly.GetType("App.Root")!;
            Assert.Equal(3, (int)type.GetProperty("Value")!.GetValue(read)!);
            Assert.Equal(0, (int)type.GetProperty("value")!.GetValue(read)!);
        });
    }
}
