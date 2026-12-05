using System.Linq;
using Xunit;

namespace Neemle.JsonLite.Tests;

// Provenance (JSON-3, FULL, round 2): proposed in the cross-agent attack review, placed unchanged apart from this header.
public sealed partial class GeneratorTests
{
    [Fact]
    public void A_present_null_string_condition_is_reported_and_the_member_is_kept()
    {
        var run = Run("""
            [assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.Payload))]
            namespace App;

            public sealed class HideAttribute : System.Attribute
            {
                public string? Condition { get; set; }
            }

            public sealed class Payload
            {
                public int Sentinel { get; set; }
                [Hide(Condition = null)] public int Value { get; set; }
            }
            """, ("JsonLiteIgnoreAttributes", "App.HideAttribute"));

        Assert.True(run.Exception is null, run.Exception?.ToString());
        Assert.Contains(run.Diagnostics, d =>
            d.Id == "JSONLITE004" && d.GetMessage().Contains("Condition = "));
        CodeText.Contains("WritePropertyName(\"sentinel\")", run.Text);
        CodeText.Contains("WritePropertyName(\"value\")", run.Text);
    }
}
