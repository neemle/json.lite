using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;

namespace Neemle.JsonLite.Emit;

public static class JsonLiteRoots
{
    public const string RootAttributeName = "Neemle.JsonLite.JsonLiteRootAttribute";

    public static ImmutableArray<ITypeSymbol> Collect(Compilation compilation, IEnumerable<string> rootAttributeNames,
        CancellationToken cancellationToken = default)
    {
        // A root is kept once (the same type up to nullable annotation), in the order the compilation declares them: the roots
        // are read from source, so a type is no larger than its text. The planner admits each one before it walks or names it.
        var found = new List<ITypeSymbol>();
        var seen = new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default);
        void Add(ITypeSymbol type)
        {
            if (type.TypeKind == TypeKind.Error) return;
            var stripped = Planner.Strip(type);
            if (seen.Add(stripped)) found.Add(stripped);
        }

        foreach (var attribute in compilation.Assembly.GetAttributes())
            if (attribute.AttributeClass is { } c && Planner.MetadataName(c) == RootAttributeName
                && AttributeArguments.TryRead<ITypeSymbol>(attribute.ConstructorArguments.FirstOrDefault(), out var root))
                Add(root);

        var names = rootAttributeNames?.Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n.Trim())
            .ToImmutableHashSet(StringComparer.Ordinal) ?? ImmutableHashSet<string>.Empty;
        Walk(compilation.Assembly.GlobalNamespace, names, Add, cancellationToken);

        return found.ToImmutableArray();
    }

    private static void Walk(INamespaceOrTypeSymbol container, ImmutableHashSet<string> names, Action<ITypeSymbol> add,
        CancellationToken cancellationToken)
    {
        foreach (var member in container.GetMembers())
        {
            cancellationToken.ThrowIfCancellationRequested();
            switch (member)
            {
                case INamespaceSymbol ns:
                    Walk(ns, names, add, cancellationToken);
                    break;
                case INamedTypeSymbol type:
                    if (!type.Locations.Any(l => l.IsInSource)) break;
                    if (Carries(type, names)) add(type);
                    foreach (var attribute in type.GetAttributes())
                        if (attribute.AttributeClass is { } marker && Planner.MetadataName(marker) == RootAttributeName)
                            add(attribute.ConstructorArguments.Length == 1 && AttributeArguments.TryRead<ITypeSymbol>(attribute.ConstructorArguments[0], out var named)
                                ? named
                                : type);
                    foreach (var inner in type.GetMembers())
                    {
                        switch (inner)
                        {
                            case IPropertySymbol p when Carries(p, names): add(p.Type); break;
                            case IFieldSymbol f when Carries(f, names): add(f.Type); break;
                            case IMethodSymbol m:
                                foreach (var parameter in m.Parameters)
                                    if (Carries(parameter, names)) add(parameter.Type);
                                break;
                        }
                    }
                    Walk(type, names, add, cancellationToken);
                    break;
            }
        }
    }

    private static bool Carries(ISymbol symbol, ImmutableHashSet<string> names) =>
        symbol.GetAttributes().Any(a => names.Contains(Planner.MetadataName(a.AttributeClass!)));
}
