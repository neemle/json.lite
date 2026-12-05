using Xunit;

namespace Neemle.JsonLite.Tests;

// Provenance (JSON-3, FULL pass 2, round 1): proposed in the cross-agent attack review, placed unchanged apart from this header.
public sealed partial class GeneratorTests
{
    [Fact]
    public void Recognized_condition_is_matched_even_when_an_earlier_alias_has_the_same_value()
    {
        var run = Run("""
            [assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.Payload))]
            namespace App;

            public enum Condition : long
            {
                Alias = 7,
                Always = 7,
            }

            public sealed class HideAttribute : System.Attribute
            {
                public Condition Condition { get; set; }
            }

            public sealed class Payload
            {
                public int Sentinel { get; set; }

                [Hide(Condition = Condition.Always)]
                public int Secret { get; set; }
            }
            """, ("JsonLiteIgnoreAttributes", "App.HideAttribute"));

        Assert.True(run.Exception is null, run.Exception?.ToString());
        Assert.Empty(run.Diagnostics);
        CodeText.Contains("WritePropertyName(\"sentinel\")", run.Text);
        CodeText.DoesNotContain("WritePropertyName(\"secret\")", run.Text);
    }
}
