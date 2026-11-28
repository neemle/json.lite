using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace Neemle.JsonLite.Emit;

public sealed class JsonLitePlan : IEquatable<JsonLitePlan>
{
    private readonly ImmutableArray<string> diagnosticKeys;

    internal JsonLitePlan(ImmutableArray<TypeShape> types, ImmutableArray<Diagnostic> diagnostics)
    {
        Types = types;
        Diagnostics = diagnostics;
        RegisteredTypes = types.Where(t => t.Register).Select(t => t.Display).OrderBy(s => s, StringComparer.Ordinal).ToImmutableArray();
        diagnosticKeys = diagnostics.Select(d => d.ToString()).ToImmutableArray();
    }

    public ImmutableArray<Diagnostic> Diagnostics { get; }

    public ImmutableArray<string> RegisteredTypes { get; }

    public bool IsEmpty => RegisteredTypes.IsEmpty;

    internal ImmutableArray<TypeShape> Types { get; }

    public bool Equals(JsonLitePlan? other) =>
        other is not null && Types.SequenceEqual(other.Types) && diagnosticKeys.SequenceEqual(other.diagnosticKeys);

    public override bool Equals(object? obj) => Equals(obj as JsonLitePlan);

    public override int GetHashCode()
    {
        var hash = 17;
        foreach (var type in Types) hash = unchecked(hash * 31 + type.GetHashCode());
        return unchecked(hash * 31 + diagnosticKeys.Length);
    }
}
