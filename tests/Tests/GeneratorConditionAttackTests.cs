using System.Linq;
using Xunit;

namespace Neemle.JsonLite.Tests;

// Provenance (JSON-3, FULL, round 1): proposed in the cross-agent attack review, placed unchanged apart from this header.
public sealed partial class GeneratorTests
{
    [Fact]
    public void Array_constructor_and_condition_do_not_crash_when_attribute_is_also_a_name_attribute()
    {
        var run = Run("""
            [assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.Payload))]
            namespace App;

            public sealed class HideAttribute : System.Attribute
            {
                public HideAttribute(params int[] reasons) { }
                public int[]? Condition { get; set; }
            }

            public sealed class Payload
            {
                [Hide(1, 2, Condition = new int[] { 3 })]
                public int Value { get; set; }
            }
            """,
            ("JsonLiteIgnoreAttributes", "App.HideAttribute"),
            ("JsonLiteNameAttributes", "App.HideAttribute"));

        Assert.True(run.Exception is null, run.Exception?.ToString());
        Assert.Contains(run.Diagnostics, d =>
            d.Id == "JSONLITE004" && d.GetMessage().Contains("Condition = Array"));
        CodeText.Contains("WritePropertyName(\"value\")", run.Text);
    }
}
