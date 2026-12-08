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
// override, or Root when nothing overrides it). The attribute arrays and Ignore are the effective ones, each of a kind of
// attribute under the one policy PropertySlots states: Names the name attributes, Required the required markers, StringEnum
// the string-enum markers and the [JsonConverter] attributes (what marks a string enum), Reported the attributes json.lite
// does not support and the [JsonConverter] attributes (checked by the planner, which reports what it does not know).
// Inclusion is decided once, here.
internal sealed record PropertySlot(
    string Name,
    IPropertySymbol Root,
    IPropertySymbol MostDerived,
    ImmutableArray<AttributeData> Names,
    ImmutableArray<AttributeData> Required,
    ImmutableArray<AttributeData> StringEnum,
    ImmutableArray<AttributeData> Reported,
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
    //   - so is every other kind of attribute, each kind on its own: the name attributes, the required markers, the string-enum
    //     markers, the [JsonConverter] attributes and each attribute json.lite does not support are those of the most
    //     derived declaration that carries one of the kind, and every attribute of the kind that declaration carries counts
    //     (a declaration with two name attributes keeps both; the option list breaks the tie). A name attribute with no
    //     string for an argument carries no name. A kind no declaration carries is empty. Kinds are independent of each other
    //     (an attribute class that is two kinds by configuration is read once per kind), and a hiding member starts a slot
    //     of its own as above, so the declarations it hides give it nothing.
    private List<PropertySlot> ResolveSlots(Sized sized)
    {
        var type = (INamedTypeSymbol)sized.Type;
        var display = sized.Display;
        var declared = new List<IPropertySymbol>();
        var chain = new List<INamedTypeSymbol>();
        var levels = new Dictionary<INamedTypeSymbol, int>(SymbolEqualityComparer.Default);
        for (var current = type; current is not null && current.SpecialType != SpecialType.System_Object
             && current.SpecialType != SpecialType.System_ValueType; current = current.BaseType)
        {
            levels.Add(current, chain.Count);
            chain.Add(current);
            foreach (var property in current.GetMembers().OfType<IPropertySymbol>())
                if (!property.IsStatic && !property.IsIndexer && property.DeclaredAccessibility == Accessibility.Public)
                    declared.Add(property);
        }
        // The declarations of each root (the root and every override of it along the chain), found once and kept in the order
        // they were declared, so the work does not grow with the number of roots times the number of declarations.
        var byRoot = new Dictionary<IPropertySymbol, List<IPropertySymbol>>(SymbolEqualityComparer.Default);
        var rootOf = new Dictionary<IPropertySymbol, IPropertySymbol>(SymbolEqualityComparer.Default);
        var path = new List<IPropertySymbol>();
        foreach (var property in declared)
        {
            var key = RootOf(property, rootOf, path);
            if (!byRoot.TryGetValue(key, out var group)) byRoot.Add(key, group = new List<IPropertySymbol>());
            group.Add(property);
        }
        // One slot per name: the first root of it, and the level of the type that declares the member the type exposes.
        var roots = new List<IPropertySymbol>();
        var declaringLevels = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var root in declared)
            if (!root.IsOverride && !declaringLevels.ContainsKey(root.Name))
            {
                roots.Add(root);
                declaringLevels.Add(root.Name, levels[byRoot[root][0].ContainingType!]);
            }
        var hiding = HidingNames(chain, declaringLevels);
        var slots = new List<PropertySlot>();
        foreach (var root in roots)
        {
            var declarations = byRoot[root];
            // Every declaration is read, so an ignore attribute that cannot be read is reported wherever it is written.
            var ignore = declarations.Select(d => Ignore(d.GetAttributes(), d, display)).ToList().FirstOrDefault(kind => kind is not null)
                ?? IgnoreKind.None;
            var inclusion = hiding.Contains(root.Name) ? Inclusion.Unsupported : Include(root, ignore, display);
            // Whether a [JsonConverter] is read at all (HonorJsonConverterAttribute) is the planner's to decide where it reads one.
            var converters = Winning(declarations, a => Is(a, JsonConverterAttribute));
            slots.Add(new PropertySlot(root.Name, root, declarations[0],
                Winning(declarations, a => options.NameAttributes.Any(n => Is(a, n)) && AttributeArguments.FirstString(a) is not null),
                Winning(declarations, a => Is(a, JsonLiteRequired) || Is(a, JsonRequiredAttribute)),
                Winning(declarations, a => options.StringEnumAttributes.Any(n => Is(a, n))).AddRange(converters),
                Reported(declarations), ignore, inclusion));
        }
        return slots;
    }

    // The attributes of one kind of a slot: those of the most derived declaration that carries one, none when no declaration does.
    private static ImmutableArray<AttributeData> Winning(List<IPropertySymbol> declarations, Func<AttributeData, bool> ofKind)
    {
        foreach (var declaration in declarations)
        {
            var own = declaration.GetAttributes().Where(ofKind).ToImmutableArray();
            if (own.Length > 0) return own;
        }
        return ImmutableArray<AttributeData>.Empty;
    }

    // What the planner checks and reports: each attribute json.lite does not support, and [JsonConverter], is a kind of its own, and
    // every instance of it comes from the most derived declaration that carries it. One pass, most derived declaration first, and a
    // declaration's attributes in the order they are written, so a type with no override reports in the order it always did (a
    // repeated instance is the same report, which the planner folds). A kind is taken from a declaration only once every attribute
    // of that declaration has been looked at, so all instances on the one winning declaration are kept.
    private static ImmutableArray<AttributeData> Reported(List<IPropertySymbol> declarations)
    {
        var taken = new HashSet<string>(StringComparer.Ordinal);
        var found = ImmutableArray.CreateBuilder<AttributeData>();
        foreach (var declaration in declarations)
        {
            var own = declaration.GetAttributes().Select(a => (Attribute: a, Name: MetadataName(a.AttributeClass!)))
                .Where(a => a.Name == JsonConverterAttribute || UnsupportedAttributes.Contains(a.Name)).ToList();
            found.AddRange(own.Where(a => !taken.Contains(a.Name)).Select(a => a.Attribute));
            taken.UnionWith(own.Select(a => a.Name));
        }
        return found.ToImmutable();
    }

    // The generated code reads and writes a member by its name on a value of the type, so a member of that name in a more
    // derived type than the slot's declaration (a field, a method, a nested type, a non-public property) that the generated
    // code can reach would be bound instead of the property. The property is then out of reach and is not serialized.
    // This is the set of names that have such a member: the chain is walked once for all names (level 0 is the type itself,
    // then its base, and so on), and a member is looked at only in a type above the one that declares its name's slot, as
    // when one slot was checked at a time (a type with a huge constructed base is never asked about its own members). A name
    // with several such members is checked at each of them, where one slot stopped at the first.
    private HashSet<string> HidingNames(List<INamedTypeSymbol> chain, Dictionary<string, int> declaringLevels)
    {
        var hiding = new HashSet<string>(StringComparer.Ordinal);
        for (var level = 0; level < chain.Count; level++)
            foreach (var member in chain[level].GetMembers())
                if (declaringLevels.TryGetValue(member.Name, out var declaring) && level < declaring && !member.IsOverride
                    && compilation.IsSymbolAccessibleWithin(member, compilation.Assembly))
                    hiding.Add(member.Name);
        return hiding;
    }

    // The virtual member a property overrides, through every override between them (the property itself when it overrides nothing).
    // Each symbol is answered once per call of ResolveSlots: the walk up the chain stops at the first symbol already answered
    // (known), and every symbol it passed is given the root it found, so a property overridden at each of N levels costs N reads of
    // OverriddenProperty and not N(N+1)/2. The symbols are keyed as the groups of ResolveSlots are (SymbolEqualityComparer.Default).
    private static IPropertySymbol RootOf(IPropertySymbol property, Dictionary<IPropertySymbol, IPropertySymbol> known, List<IPropertySymbol> path)
    {
        path.Clear();
        var current = property;
        IPropertySymbol root;
        while (!known.TryGetValue(current, out root!))
        {
            path.Add(current);
            if (current.OverriddenProperty is not { } overridden)
            {
                root = current;
                break;
            }
            current = overridden;
        }
        foreach (var visited in path) known[visited] = root;
        return root;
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
