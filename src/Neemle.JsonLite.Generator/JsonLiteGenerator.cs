using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Neemle.JsonLite.Emit;

namespace Neemle.JsonLite.Generator;

[Generator]
public sealed class JsonLiteGenerator : IIncrementalGenerator
{
    internal const string HintName = "JsonLite.Codecs.g.cs";

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var settings = context.AnalyzerConfigOptionsProvider.Select(static (o, _) => Settings.From(o.GlobalOptions));
        var output = context.CompilationProvider.Combine(settings).Select(static (pair, cancellation) =>
        {
            var (compilation, settings) = pair;
            if (settings.Embedded) return Output.None;
            var roots = JsonLiteRoots.Collect(compilation, settings.RootAttributes, cancellation);
            var plan = JsonLiteEmitter.Plan(compilation, roots, settings.Options, cancellation);
            return new Output(plan, JsonLiteEmitter.DefaultNamespace(compilation));
        });
        context.RegisterSourceOutput(output, static (spc, result) =>
        {
            if (result.Plan is null) return;
            foreach (var diagnostic in result.Plan.Diagnostics) spc.ReportDiagnostic(diagnostic);
            if (!result.Plan.IsEmpty) spc.AddSource(HintName, JsonLiteEmitter.Render(result.Plan, result.Namespace));
        });
    }

    private sealed record Output(JsonLitePlan? Plan, string Namespace)
    {
        public static Output None { get; } = new(null, "");
    }

    private sealed class Settings
    {
        public bool Embedded { get; private set; }

        public ImmutableArray<string> RootAttributes { get; private set; }

        public JsonLiteEmitOptions Options { get; private set; } = JsonLiteEmitOptions.Default;

        public static Settings From(AnalyzerConfigOptions options) => new()
        {
            Embedded = string.Equals(Read(options, "JsonLiteEmbedded"), "true", StringComparison.OrdinalIgnoreCase),
            RootAttributes = List(options, "JsonLiteRootAttributes"),
            Options = JsonLiteEmitOptions.FromBuildProperties(options),
        };

        private static string Read(AnalyzerConfigOptions options, string property) =>
            options.TryGetValue("build_property." + property, out var value) ? value.Trim() : "";

        private static ImmutableArray<string> List(AnalyzerConfigOptions options, string property) =>
            ImmutableArray.Create(Read(options, property).Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries))
                .RemoveAll(string.IsNullOrWhiteSpace);
    }
}
