using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace Neemle.JsonLite.Emit;

// What an ignore attribute says: Never (keep the member), or one of the three conditions json.lite implements. None is the
// effective kind of a slot no declaration of which carries an ignore attribute.
internal enum IgnoreKind
{
    None,
    Never,
    Always,
    WhenWritingNull,
    WhenWritingDefault,
}

// Whether a property slot takes part in the codec. Excluded: left out of the codec, write and read, but its JSON name and
// position are still taken and a constructor parameter bound to it receives a default. Serialized: written and, when it has
// a public setter, read. Unsupported: not serialized and nothing is reserved for it (reported, or not public at all, or
// hidden by another member of a more derived type that the generated code would reach by the same name instead).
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
    // derived type to the base. THE POLICY, one for every slot:
    //   - the ignore attribute of a slot is that of the most derived declaration of it that carries one; a declaration that
    //     carries none (no ignore attribute, or one whose Condition cannot be read, which is reported) defers to the next
    //     base declaration, and an explicit Never counts as carrying one. A member that hides a base member starts a slot
    //     of its own: what it hides is no declaration of it;
    //   - every other attribute (name, required, string enum, unsupported) is read from the root declaration, as it was
    //     before overrides were looked at.
    private List<PropertySlot> ResolveSlots(Sized sized)
    {
        var type = (INamedTypeSymbol)sized.Type;
        var display = sized.Display;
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
            var declarations = declared.Where(p => SymbolEqualityComparer.Default.Equals(RootOf(p), root)).ToList();
            // Every declaration is read, so an ignore attribute that cannot be read is reported wherever it is written.
            var ignore = declarations.Select(d => Ignore(d.GetAttributes(), d, display)).ToList().FirstOrDefault(kind => kind is not null)
                ?? IgnoreKind.None;
            var inclusion = IsHidden(type, declarations[0]) ? Inclusion.Unsupported : Include(root, ignore, display);
            slots.Add(new PropertySlot(root.Name, root, declarations[0], root.GetAttributes(), ignore, inclusion));
        }
        return slots;
    }

    // The generated code reads and writes a member by its name on a value of the type, so a member of that name in a more
    // derived type than the slot's declaration (a field, a method, a nested type, a non-public property) that the generated
    // code can reach would be bound instead of the property. The property is then out of reach and is not serialized.
    private bool IsHidden(INamedTypeSymbol type, IPropertySymbol declaration)
    {
        for (var current = type; !SymbolEqualityComparer.Default.Equals(current, declaration.ContainingType); current = current.BaseType!)
            if (current.GetMembers(declaration.Name).Any(m => !m.IsOverride && compilation.IsSymbolAccessibleWithin(m, compilation.Assembly)))
                return true;
        return false;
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
            Report(JsonLiteDiagnostics.UnsupportedType, root.Locations.FirstOrDefault(),
                Admit(root.Type, root.Locations.FirstOrDefault(), display + "." + root.Name).Display, display + "." + root.Name,
                "a member with a setter and no public getter is not supported");
        return Inclusion.Unsupported;
    }
}
