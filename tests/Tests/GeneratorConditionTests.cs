using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace Neemle.JsonLite.Tests;

// JSON-3: a configured ignore attribute whose Condition is not an enum value. Roslyn's TypedConstant.Value throws for an
// array, so the planner must classify the argument by its Kind before it reads the value.
public sealed partial class GeneratorTests
{
    private const string ArrayHide = """
        [assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.Payload))]
        namespace App;

        [System.AttributeUsage(System.AttributeTargets.Property)]
        public sealed class HideAttribute : System.Attribute
        {
            public int[]? Condition { get; set; }
        }
        """;

    private static (string Key, string Value) Hide => ("JsonLiteIgnoreAttributes", "App.HideAttribute");

    private static void NoException(RunResult run) => Assert.True(run.Exception is null, run.Exception?.ToString());

    [Fact]
    public void An_array_valued_Condition_is_reported_and_does_not_throw_and_the_member_is_kept()
    {
        var run = Run(ArrayHide + """

            public sealed class Payload
            {
                public int Sentinel { get; set; }
                [Hide(Condition = new int[] { 1 })] public int Value { get; set; }
            }
            """, Hide);

        NoException(run);
        Assert.Equal(1, run.Diagnostics.Count(d => d.Id == "JSONLITE004" && d.GetMessage().Contains("Condition = Array")));
        Assert.DoesNotContain(run.Diagnostics, d => d.Id == "CS8785");
        CodeText.Contains("WritePropertyName(\"sentinel\")", run.Text);
        CodeText.Contains("WritePropertyName(\"value\")", run.Text);
    }

    [Fact]
    public void An_empty_and_a_null_array_Condition_are_reported_too()
    {
        var run = Run(ArrayHide + """

            public sealed class Payload
            {
                [Hide(Condition = new int[0])] public int Empty { get; set; }
                [Hide(Condition = null)] public int Null { get; set; }
            }
            """, Hide);

        NoException(run);
        Assert.Equal(2, run.Diagnostics.Count(d => d.Id == "JSONLITE004" && d.GetMessage().Contains("Condition = Array")));
        CodeText.Contains("WritePropertyName(\"empty\")", run.Text);
        CodeText.Contains("WritePropertyName(\"null\")", run.Text);
    }

    [Fact]
    public void An_array_Condition_on_an_override_is_reported_and_the_virtual_member_is_planned()
    {
        var run = Run(ArrayHide + """

            public class Base { public virtual int Value { get; set; } }

            public sealed class Payload : Base
            {
                [Hide(Condition = new int[] { 1 })] public override int Value { get; set; }
            }
            """, Hide);

        NoException(run);
        Assert.Equal(1, run.Diagnostics.Count(d => d.Id == "JSONLITE004" && d.GetMessage().Contains("Condition = Array")));
        Assert.Single(Regex.Matches(run.Text, "WritePropertyName\\(\"value\"\\)"));
    }

    [Fact]
    public void An_array_Condition_on_an_override_defers_to_an_ignored_base_member()
    {
        var run = Run(ArrayHide + """

            public class Base { [Neemle.JsonLite.JsonLiteIgnore] public virtual int Value { get; set; } }

            public sealed class Payload : Base
            {
                [Hide(Condition = new int[] { 1 })] public override int Value { get; set; }
            }
            """, Hide);

        NoException(run);
        Assert.Equal(1, run.Diagnostics.Count(d => d.Id == "JSONLITE004" && d.GetMessage().Contains("Condition = Array")));
        CodeText.DoesNotContain("WritePropertyName(\"value\")", run.Text);
    }

    [Fact]
    public void A_Condition_that_is_a_type_or_cannot_be_resolved_is_reported_and_not_taken_for_an_unconditional_ignore()
    {
        var run = Run("""
            [assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.Payload))]
            namespace App;

            public sealed class HideAttribute : System.Attribute
            {
                public System.Type? Condition { get; set; }
            }

            public sealed class Payload
            {
                [Hide(Condition = typeof(int))] public int Typed { get; set; }
                [Hide(Condition = null)] public int NullType { get; set; }
                [Hide(Condition = Missing.Value)] public int Unresolved { get; set; }
            }
            """, Hide);

        NoException(run);
        Assert.Equal(3, run.Diagnostics.Count(d => d.Id == "JSONLITE004" && d.GetMessage().Contains("Condition = ")));
        CodeText.Contains("WritePropertyName(\"typed\")", run.Text);
        CodeText.Contains("WritePropertyName(\"nullType\")", run.Text);
        CodeText.Contains("WritePropertyName(\"unresolved\")", run.Text);
    }

    [Fact]
    public void A_constructor_only_array_argument_is_an_unconditional_ignore_and_does_not_throw()
    {
        var run = Run("""
            [assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.Payload))]
            namespace App;

            public sealed class HideAttribute : System.Attribute
            {
                public HideAttribute(params int[] reasons) { }
            }

            public sealed class Payload
            {
                public int Sentinel { get; set; }
                [Hide(1, 2)] public int Value { get; set; }
                [Hide] public int Bare { get; set; }
            }
            """, Hide);

        NoException(run);
        Assert.Empty(run.Diagnostics);
        CodeText.Contains("WritePropertyName(\"sentinel\")", run.Text);
        CodeText.DoesNotContain("WritePropertyName(\"value\")", run.Text);
        CodeText.DoesNotContain("WritePropertyName(\"bare\")", run.Text);
    }
}
