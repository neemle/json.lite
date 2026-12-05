using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace Neemle.JsonLite.Emit;

// How an ignore attribute reads: None for no attribute, for an explicit Never, and for one json.lite cannot read (which is
// reported), and the three conditions json.lite implements.
internal enum IgnoreKind
{
    None,
    Always,
    WhenWritingNull,
    WhenWritingDefault,
}

// Whether a property slot takes part in the codec. Excluded: left out of the codec, write and read, but its JSON name and
// position are still taken and a constructor parameter bound to it receives a default. Serialized: written and, when it has
// a public setter, read. Unsupported: not serialized and nothing is reserved for it (reported, or not public at all).
internal enum Inclusion
{
    Excluded,
    Serialized,
    Unsupported,
}

// One property of an object type as the codec sees it: every declaration of the name along the base chain folded into one.
// Root is the declaration the slot is rooted at (the most derived declaration that is not an override: the virtual member
// an override overrides, or the member that hides a base one), MostDerived the declaration the type itself exposes (an
// override, or Root when nothing overrides it). Attributes is the effective attribute set and Ignore the effective ignore
// kind, both under the one policy PropertySlots states; Inclusion is decided once, here.
internal sealed record PropertySlot(
    string Name,
    IPropertySymbol Root,
    IPropertySymbol MostDerived,
    ImmutableArray<AttributeData> Attributes,
    IgnoreKind Ignore,
    Inclusion Inclusion);

internal sealed partial class Planner
{
    // The slots of an object type, in the order their root declarations come when the chain is walked from the most
    // derived type to the base. THE POLICY: every attribute of a slot, ignore attributes included, is read from its root
    // declaration; a declaration that overrides it carries none of its own.
    private List<PropertySlot> ResolveSlots(INamedTypeSymbol type, string display)
    {
        var declared = new List<IPropertySymbol>();
        for (var current = type; current is not null && current.SpecialType != SpecialType.System_Object
             && current.SpecialType != SpecialType.System_ValueType; current = current.BaseType)
            foreach (var property in current.GetMembers().OfType<IPropertySymbol>())
                if (!property.IsStatic && !property.IsIndexer && property.DeclaredAccessibility == Accessibility.Public)
                    declared.Add(property);
        var slots = new List<PropertySlot>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var root in declared)
        {
            if (root.IsOverride || !seen.Add(root.Name)) continue;
            var mostDerived = declared.First(p => SymbolEqualityComparer.Default.Equals(RootOf(p), root));
            var attributes = root.GetAttributes();
            var ignore = Ignore(attributes, root, display);
            slots.Add(new PropertySlot(root.Name, root, mostDerived, attributes, ignore, Include(root, ignore, display)));
        }
        return slots;
    }

    private static IPropertySymbol RootOf(IPropertySymbol property)
    {
        while (property.OverriddenProperty is { } overridden) property = overridden;
        return property;
    }

    private Inclusion Include(IPropertySymbol root, IgnoreKind ignore, string display)
    {
        if (ignore == IgnoreKind.Always) return Inclusion.Excluded;
        var getter = root.GetMethod is { DeclaredAccessibility: Accessibility.Public };
        var setter = root.SetMethod is { DeclaredAccessibility: Accessibility.Public };
        if (getter) return Inclusion.Serialized;
        if (setter)
            Report(JsonLiteDiagnostics.UnsupportedType, root, Display(root.Type), display + "." + root.Name,
                "a member with a setter and no public getter is not supported");
        return Inclusion.Unsupported;
    }
}
