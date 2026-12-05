// Provenance (JSON-2, FULL, round 1): proposed in the cross-agent attack review, placed unchanged apart from this header.
// Round 1 also proposed a precedence test (a json.lite Never beside an always-ignore attribute on an override); it was
// refused as an unstated contract (documented precedence), see the item's FULL disposition, and is not part of the suite.
using System.Linq;
using Microsoft.CodeAnalysis;
using Xunit;

namespace Neemle.JsonLite.Tests;

public sealed partial class GeneratorTests
{
    [Fact]
    public void Ignored_required_override_still_produces_compilable_codec()
    {
        const string source = """
            [assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.Reply))]
            namespace App;

            public class Base
            {
                public required virtual string Secret { get; set; }
            }

            public sealed class Reply : Base
            {
                [Neemle.JsonLite.JsonLiteIgnore]
                public required override string Secret { get; set; }
            }
            """;

        var run = Run(source);
        Assert.Empty(run.Diagnostics);
        var errors = run.Output.GetDiagnostics()
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .ToArray();
        Assert.True(errors.Length == 0,
            string.Join("\n", errors.Select(e => e.ToString())) + "\n" + run.Text);
        CodeText.DoesNotContain("WritePropertyName(\"secret\")", run.Text);
    }

    // Provenance (JSON-2, FULL, round 2): proposed in the cross-agent attack review, placed unchanged.
    [Fact]
    public void Ignored_required_override_is_not_assigned_when_constructor_sets_required_members()
    {
        const string source = """
            [assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.Reply))]
            namespace App;

            public class Base
            {
                public required virtual string Secret { get; set; }
            }

            public sealed class Reply : Base
            {
                [System.Diagnostics.CodeAnalysis.SetsRequiredMembers]
                public Reply() { }

                [Neemle.JsonLite.JsonLiteIgnore]
                public required override string Secret { get; set; } = "constructor-value";
            }
            """;

        var run = Run(source);
        Assert.Empty(run.Diagnostics);
        var errors = run.Output.GetDiagnostics()
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .ToArray();
        Assert.True(errors.Length == 0,
            string.Join("\n", errors.Select(e => e.ToString())) + "\n" + run.Text);

        CodeText.DoesNotContain("WritePropertyName(\"secret\")", run.Text);
        CodeText.DoesNotContain("Secret = default!", run.Text);
    }

    // Provenance (JSON-2, FULL, round 3): proposed in the cross-agent attack review, placed unchanged.
    [Fact]
    public void Ignored_override_constructor_argument_selects_the_marked_overload()
    {
        const string source = """
            [assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.Reply))]
            namespace App;

            public class Base
            {
                public virtual int Secret { get; set; }
            }

            public sealed class Reply : Base
            {
                [Neemle.JsonLite.JsonLiteConstructor]
                public Reply(int secret) { Secret = secret; }

                public Reply(string other) { }

                [Neemle.JsonLite.JsonLiteIgnore]
                public override int Secret { get; set; }
            }
            """;

        var run = Run(source);
        Assert.Empty(run.Diagnostics);

        var errors = run.Output.GetDiagnostics()
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .ToArray();

        Assert.True(errors.Length == 0,
            string.Join("\n", errors.Select(e => e.ToString())) + "\n" + run.Text);
        CodeText.DoesNotContain("WritePropertyName(\"secret\")", run.Text);
    }

    // Provenance (JSON-2, FULL, round 4): proposed in the cross-agent attack review, placed unchanged.
    [Fact]
    public void Ignored_parameter_with_explicit_null_default_selects_marked_constructor()
    {
        const string source = """
            [assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.Reply))]
            namespace App;

            public sealed class Reply
            {
                [Neemle.JsonLite.JsonLiteConstructor]
                public Reply(string? secret = null) { Secret = secret; }

                public Reply(int other) { }

                [Neemle.JsonLite.JsonLiteIgnore]
                public string? Secret { get; set; }
            }
            """;

        var run = Run(source);
        Assert.Empty(run.Diagnostics);

        var errors = run.Output.GetDiagnostics()
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .ToArray();

        Assert.True(errors.Length == 0,
            string.Join("\n", errors.Select(e => e.ToString())) + "\n" + run.Text);
        CodeText.DoesNotContain("WritePropertyName(\"secret\")", run.Text);
    }

    // Provenance (JSON-2 slot policy, FULL, round 1): proposed in the cross-agent attack review, placed unchanged.
    [Fact]
    public void Ignored_constructor_slot_does_not_bind_to_a_case_distinct_live_slot()
    {
        const string source = """
            [assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.C))]
            namespace App;
            public sealed class C
            {
                [Neemle.JsonLite.JsonLiteConstructor]
                public C(int Secret) { this.Secret = Secret; }

                [Neemle.JsonLite.JsonLiteIgnore]
                public int Secret { get; }

                [System.Text.Json.Serialization.JsonPropertyName("public")]
                public int secret { get; set; }
            }
            """;

        var run = Run(source);
        Assert.Null(run.Exception);

        // Rejecting the ambiguous names is also safe.
        if (run.Diagnostics.Any(d => d.Id == "JSONLITE003")) return;

        Assert.Empty(run.Diagnostics);
        Assert.True(run.Output.GetDiagnostics().All(
            d => d.Severity != Microsoft.CodeAnalysis.DiagnosticSeverity.Error), Errors(run));
        CodeText.DoesNotContain("int a0 = m0;", run.Text);
    }

    // Provenance (JSON-2 slot policy, FULL, round 2): proposed in the cross-agent attack review, placed unchanged.
    [Fact]
    public void Ignored_field_hiding_an_unignored_override_is_not_accessed()
    {
        const string source = """
            [assembly: Neemle.JsonLite.JsonLiteRoot(typeof(App.Leaf))]
            namespace App;

            public class Base
            {
                [System.Text.Json.Serialization.JsonIgnore]
                public virtual int Secret { get; set; }
            }

            public class Middle : Base
            {
                [Neemle.JsonLite.JsonLiteIgnore(
                    Neemle.JsonLite.JsonLiteIgnoreCondition.Never)]
                public override int Secret { get; set; }
            }

            public sealed class Leaf : Middle
            {
                [System.Text.Json.Serialization.JsonIgnore]
                public new int Secret;
            }
            """;

        var run = Run(source);
        Assert.Null(run.Exception);

        // Rejecting the shape is also safe.
        if (run.Diagnostics.Any(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error))
            return;

        Assert.True(run.Output.GetDiagnostics().All(
            d => d.Severity != Microsoft.CodeAnalysis.DiagnosticSeverity.Error),
            Errors(run));

        var field = run.Output.GetTypeByMetadataName("App.Leaf")!
            .GetMembers("Secret")
            .OfType<Microsoft.CodeAnalysis.IFieldSymbol>()
            .Single();

        foreach (var tree in run.Output.SyntaxTrees.Skip(1))
        {
            var model = run.Output.GetSemanticModel(tree);
            var accesses = tree.GetRoot().DescendantNodes()
                .OfType<Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax>();

            Assert.DoesNotContain(accesses, access =>
                Microsoft.CodeAnalysis.SymbolEqualityComparer.Default.Equals(
                    model.GetSymbolInfo(access).Symbol, field));
        }
    }
}
