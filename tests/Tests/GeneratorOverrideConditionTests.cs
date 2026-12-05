using System.Text.RegularExpressions;
using Xunit;

namespace Neemle.JsonLite.Tests;

// Moved here from JSON-3: what an ignore attribute whose Condition cannot be read does on an override (JSON-2's slot policy).
public sealed partial class GeneratorTests
{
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
}
