using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Neemle.JsonLite.Emit;

internal sealed partial class Planner
{
    private const string JsonConverterAttribute = "System.Text.Json.Serialization.JsonConverterAttribute";
    private const string JsonConstructorAttribute = "System.Text.Json.Serialization.JsonConstructorAttribute";
    private const string JsonRequiredAttribute = "System.Text.Json.Serialization.JsonRequiredAttribute";
    private const string JsonUnmappedMemberHandlingAttribute = "System.Text.Json.Serialization.JsonUnmappedMemberHandlingAttribute";
    private const string StringEnumConverter = "System.Text.Json.Serialization.JsonStringEnumConverter";
    private const string JsonLiteRequired = "Neemle.JsonLite.JsonLiteRequiredAttribute";
    private const string JsonLiteConstructor = "Neemle.JsonLite.JsonLiteConstructorAttribute";
    private const string SetsRequiredMembers = "System.Diagnostics.CodeAnalysis.SetsRequiredMembersAttribute";
    private const string JsonLiteDisallowUnmapped = "Neemle.JsonLite.JsonLiteDisallowUnmappedAttribute";

    private static readonly ImmutableHashSet<string> ListDefinitions = ImmutableHashSet.Create(StringComparer.Ordinal,
        "System.Collections.Generic.List`1", "System.Collections.Generic.IList`1", "System.Collections.Generic.ICollection`1",
        "System.Collections.Generic.IEnumerable`1", "System.Collections.Generic.IReadOnlyList`1",
        "System.Collections.Generic.IReadOnlyCollection`1");

    private static readonly ImmutableHashSet<string> DictionaryDefinitions = ImmutableHashSet.Create(StringComparer.Ordinal,
        "System.Collections.Generic.Dictionary`2", "System.Collections.Generic.IDictionary`2",
        "System.Collections.Generic.IReadOnlyDictionary`2");

    private static readonly ImmutableHashSet<string> UnsupportedAttributes = ImmutableHashSet.Create(StringComparer.Ordinal,
        "System.Text.Json.Serialization.JsonExtensionDataAttribute", "System.Text.Json.Serialization.JsonPolymorphicAttribute",
        "System.Text.Json.Serialization.JsonDerivedTypeAttribute", "System.Text.Json.Serialization.JsonNumberHandlingAttribute",
        "System.Text.Json.Serialization.JsonPropertyOrderAttribute", "System.Text.Json.Serialization.JsonIncludeAttribute",
        "System.Text.Json.Serialization.JsonObjectCreationHandlingAttribute");

    private readonly Compilation compilation;
    private readonly JsonLiteEmitOptions options;
    private readonly CancellationToken cancellation;
    private readonly Dictionary<string, TypeShape?> shapes = new(StringComparer.Ordinal);
    private readonly List<Diagnostic> diagnostics = new();
    private readonly HashSet<string> registered = new(StringComparer.Ordinal);
    private readonly HashSet<string> building = new(StringComparer.Ordinal);
    private readonly HashSet<string> closedTypes = new(StringComparer.Ordinal);

    private Planner(Compilation compilation, JsonLiteEmitOptions options, CancellationToken cancellation)
    {
        this.compilation = compilation;
        this.options = options;
        this.cancellation = cancellation;
    }

    internal static JsonLitePlan Plan(Compilation compilation, IEnumerable<ITypeSymbol> roots, JsonLiteEmitOptions options,
        CancellationToken cancellation)
    {
        var planner = new Planner(compilation, options, cancellation);
        foreach (var (property, value) in options.InvalidSettings)
            planner.diagnostics.Add(Diagnostic.Create(JsonLiteDiagnostics.InvalidBuildProperty, Location.None, property, value,
                property == "JsonLiteNaming" ? "CamelCase or AsDeclared" : "Number or String"));
        var mark = 0;
        try
        {
            foreach (var root in roots)
            {
                cancellation.ThrowIfCancellationRequested();
                mark = planner.diagnostics.Count;
                planner.Root(root);
            }
        }
        catch (Exhausted exhausted)
        {
            // An error plan: a completed shape may name one that was abandoned, so none is kept and nothing is generated. What
            // the root being planned reported before the limit was found is dropped with it (it is a report on a type that
            // was not planned to the end); the diagnostics of the roots completed before it stay.
            planner.diagnostics.RemoveRange(mark, planner.diagnostics.Count - mark);
            planner.diagnostics.Add(exhausted.Diagnostic);
            planner.shapes.Clear();
            planner.registered.Clear();
        }
        var types = planner.shapes.Values.Where(s => s is not null).Select(s => s! with { Register = planner.registered.Contains(s.Id) })
            .OrderBy(s => s.Id, StringComparer.Ordinal).ToImmutableArray();
        var ordered = planner.diagnostics
            .GroupBy(d => d.ToString(), StringComparer.Ordinal).Select(g => g.First())
            .OrderBy(d => d.Location.SourceTree?.FilePath ?? "", StringComparer.Ordinal)
            .ThenBy(d => d.Location.SourceSpan.Start).ThenBy(d => d.Id, StringComparer.Ordinal)
            .ToImmutableArray();
        return new JsonLitePlan(types, ordered);
    }

    private void Root(ITypeSymbol root)
    {
        var site = root.Locations.FirstOrDefault();
        var sized = Admit(root, site, "a root");
        if (ContainsTypeParameter(sized.Type))
        {
            Report(JsonLiteDiagnostics.InvalidRoot, site, sized.Display, "it is an open generic type; name a closed one such as typeof(Box<int>)");
            return;
        }
        var id = Visit(sized, false, site, "a root");
        if (id is null) return;
        registered.Add(id);
    }

    private string? Visit(Sized type, bool stringEnum, Location? site, string via)
    {
        cancellation.ThrowIfCancellationRequested();
        var enumAsString = false;
        if (type.Type.TypeKind == TypeKind.Enum || IsNullableOf(type.Type, out var inner) && inner.TypeKind == TypeKind.Enum)
        {
            var enumType = type.Type.TypeKind == TypeKind.Enum ? type.Type : ((INamedTypeSymbol)type.Type).TypeArguments[0];
            enumAsString = stringEnum || options.EnumStyle == JsonLiteEnumStyle.String || MarksStringEnum(enumType.GetAttributes());
        }
        var key = type.Display + (enumAsString ? "|s" : "");
        var id = Mangle(type.Display, enumAsString);
        if (building.Contains(key)) return id;
        if (shapes.TryGetValue(key, out var known)) return known?.Id;
        // After the two lookups: a type already being built or planned needs no descent however deep the walk is. Past them,
        // every iteration of the walk is one more closed type built, so the depth and the number of types bound the walk.
        if (building.Count >= MaxDepth) throw Limit(type.Type, site, via, $"the type graph is nested more than {MaxDepth} types deep");
        // A closed type counts once, whatever its shape variants: an enum is planned as a number and as a string, two shapes.
        if (closedTypes.Add(type.Display) && closedTypes.Count > MaxTypes)
            throw Limit(type.Type, site, via, $"the plan holds more than {MaxTypes} distinct closed types");
        building.Add(key);
        var shape = Build(type, id, enumAsString, site, via);
        building.Remove(key);
        shapes[key] = shape;
        if (shape is not null && shape.Kind is ShapeKind.Object or ShapeKind.Enum)
        {
            var typeLevelString = shape.Kind != ShapeKind.Enum
                || options.EnumStyle == JsonLiteEnumStyle.String || MarksStringEnum(type.Type.GetAttributes());
            if (shape.Kind == ShapeKind.Object || typeLevelString == enumAsString) registered.Add(id);
        }
        return shape?.Id;
    }

    private TypeShape? Build(Sized sized, string id, bool enumAsString, Location? site, string via)
    {
        var type = sized.Type;
        var display = sized.Display;
        if (!compilation.IsSymbolAccessibleWithin(type, compilation.Assembly))
        {
            Report(JsonLiteDiagnostics.Inaccessible, site ?? type.Locations.FirstOrDefault(), display,
                "make the type public or internal to this assembly");
            return null;
        }
        if (type is INamedTypeSymbol named && Adapter(named) is { } adapter)
        {
            var args = new List<string>();
            foreach (var argument in named.TypeArguments)
                if (Visit(Admit(argument, site, display), false, site, display) is { } argId) args.Add(argId);
                else return null;
            return Shape(id, sized, ShapeKind.Adapter) with
            {
                Arguments = new Seq<string>(args), AdapterWrite = adapter.WriteMethod, AdapterRead = adapter.ReadMethod,
            };
        }
        if (Primitive(type) is { } primitive)
            return Shape(id, sized, ShapeKind.Primitive) with { Primitive = primitive };
        if (IsNullableOf(type, out var underlying))
            return Visit(Admit(underlying, site, via), enumAsString, site, via) is { } u
                ? Shape(id, sized, ShapeKind.Nullable) with { Arguments = new Seq<string>(new[] { u }) }
                : null;
        if (type.TypeKind == TypeKind.Enum)
            return EnumShape(sized, id, enumAsString, site);
        if (type is IArrayTypeSymbol array)
        {
            if (array.Rank != 1) return Unsupported(sized, site, via, "only single-dimension arrays are supported");
            if (array.ElementType.SpecialType == SpecialType.System_Byte)
                return Unsupported(sized, site, via, "System.Text.Json writes byte[] as a base64 string, which json.lite does not write; use List<byte> for an array of numbers or an adapter");
            return Visit(Admit(array.ElementType, site, display), false, site, display) is { } e
                ? Shape(id, sized, ShapeKind.Array) with { Arguments = new Seq<string>(new[] { e }) }
                : null;
        }
        if (type is INamedTypeSymbol generic && generic.IsGenericType)
        {
            var definition = MetadataName(generic.OriginalDefinition);
            if (ListDefinitions.Contains(definition))
                return Visit(Admit(generic.TypeArguments[0], site, display), false, site, display) is { } e
                    ? Shape(id, sized, ShapeKind.List) with { Arguments = new Seq<string>(new[] { e }) }
                    : null;
            if (DictionaryDefinitions.Contains(definition))
            {
                if (generic.TypeArguments[0].SpecialType != SpecialType.System_String)
                    return Unsupported(sized, site, via, "dictionary keys must be strings");
                return Visit(Admit(generic.TypeArguments[1], site, display), false, site, display) is { } v
                    ? Shape(id, sized, ShapeKind.Dictionary) with { Arguments = new Seq<string>(new[] { v }) }
                    : null;
            }
        }
        if (type.SpecialType == SpecialType.System_Object)
            return Unsupported(sized, site, via, "object has no shape to write; use JsonLiteValue for arbitrary JSON");
        if (type.TypeKind == TypeKind.Interface)
            return Unsupported(sized, site, via, "an interface is not expanded; use a concrete type or an adapter");
        if (type.TypeKind == TypeKind.Delegate)
            return Unsupported(sized, site, via, "a delegate is not data");
        // Enums, arrays, interfaces and delegates are settled above; what is left besides a class or a struct (a pointer,
        // a function pointer, dynamic, an unresolved type) has no shape.
        if (type.TypeKind is not (TypeKind.Class or TypeKind.Struct))
            return Unsupported(sized, site, via, "the type has no JSON shape");
        if (type.IsAbstract)
            return Unsupported(sized, site, via, "an abstract type is not expanded; use a concrete type or an adapter");
        if (type is INamedTypeSymbol { IsTupleType: true })
            return Unsupported(sized, site, via, "tuples are not supported; use a record");
        if (type.IsStatic || type.IsRefLikeType)
            return Unsupported(sized, site, via, "the type has no JSON shape");
        if (IsFramework(type))
            return Unsupported(sized, site, via, "a framework type is not expanded into its properties; use a supported type or an adapter");
        return ObjectShape(sized, id, site);
    }

    private TypeShape? ObjectShape(Sized sized, string id, Location? site)
    {
        var type = (INamedTypeSymbol)sized.Type;
        var display = sized.Display;
        CheckUnsupportedAttributes(type.Locations.FirstOrDefault(), type.GetAttributes(), display);
        var members = new List<MemberShape>();
        var entries = new List<(string JsonName, int Member)>();
        var slots = ResolveSlots(sized);
        foreach (var slot in slots)
        {
            // The accessors, the type and the attributes are the root's; a diagnostic points at the declaration the type exposes.
            var property = slot.Root;
            var exposed = slot.MostDerived;
            if (slot.Inclusion == Inclusion.Excluded)
            {
                entries.Add((JsonName(property, slot.Attributes), -1));
                continue;
            }
            if (slot.Inclusion == Inclusion.Unsupported) continue;
            CheckUnsupportedAttributes(property.Locations.FirstOrDefault(), slot.Attributes, display + "." + slot.Name);
            var memberString = MarksStringEnum(slot.Attributes);
            var propertyType = Admit(property.Type, exposed.Locations.FirstOrDefault(), display + "." + slot.Name);
            var typeId = Visit(propertyType, memberString, exposed.Locations.FirstOrDefault(), display + "." + slot.Name);
            if (typeId is null) continue;
            var setter = property.SetMethod is { DeclaredAccessibility: Accessibility.Public };
            var assign = !setter ? Assign.None : property.SetMethod!.IsInitOnly ? Assign.Init : Assign.Setter;
            var whenNotNull = slot.Ignore == IgnoreKind.WhenWritingNull && CanBeNull(property.Type);
            members.Add(new MemberShape(property.Name, JsonName(property, slot.Attributes), typeId, propertyType.Display,
                assign, property.IsRequired || exposed.IsRequired || slot.Attributes.Any(a => Is(a, JsonLiteRequired) || Is(a, JsonRequiredAttribute)),
                whenNotNull, slot.Ignore == IgnoreKind.WhenWritingDefault));
            entries.Add((members[members.Count - 1].JsonName, members.Count - 1));
        }
        TakeIgnoredSlots(entries, members);
        var duplicates = members.GroupBy(m => m.JsonName, StringComparer.Ordinal).Where(g => g.Count() > 1);
        foreach (var duplicate in duplicates)
            Report(JsonLiteDiagnostics.DuplicateName, type.Locations.FirstOrDefault(), display, duplicate.Key);
        if (!Constructor(sized, members, slots, out var chosen, out var arguments)) return null;
        return Shape(id, sized, ShapeKind.Object) with
        {
            Members = new Seq<MemberShape>(members),
            Creation = new CreationShape(new Seq<ArgumentShape>(arguments), new Seq<InitShape>(Initializers(type, chosen, members))),
            DisallowUnmapped = DisallowsUnmapped(type),
        };
    }

    private bool Constructor(Sized sized, List<MemberShape> members, List<PropertySlot> slots,
        out IMethodSymbol chosen, out List<ArgumentShape> arguments)
    {
        var type = (INamedTypeSymbol)sized.Type;
        arguments = new List<ArgumentShape>();
        chosen = null!;
        var constructors = type.InstanceConstructors.Where(c => !c.IsImplicitlyDeclared || c.Parameters.Length == 0).ToList();
        var marked = constructors.Where(c => c.GetAttributes().Any(a => Is(a, JsonLiteConstructor) || Is(a, JsonConstructorAttribute))).ToList();
        if (marked.Count > 1)
            return Fail(sized, "more than one constructor carries [JsonLiteConstructor] or [JsonConstructor]");
        if (marked.Count == 1) chosen = marked[0];
        else
        {
            var visible = constructors.Where(c => c.DeclaredAccessibility == Accessibility.Public && !IsCopyConstructor(type, c)).ToList();
            // A struct always has a public parameterless constructor (an implicit one when it declares none), except in code
            // C# refuses; then it is read like a class.
            chosen = visible.FirstOrDefault(c => c.Parameters.Length == 0)!;
            if (chosen is null)
            {
                if (visible.Count != 1)
                    return Fail(sized, visible.Count == 0
                        ? "it has no public constructor"
                        : "it has several public constructors and none without parameters; mark one with [JsonLiteConstructor]");
                chosen = visible[0];
            }
        }
        if (!compilation.IsSymbolAccessibleWithin(chosen, compilation.Assembly))
            return Fail(sized, "the chosen constructor is not accessible to this assembly");
        // The slots a parameter can bind to, indexed once: a slot binds when it is serialized (a member exists for it) or excluded.
        // The index keeps the slot order, so a message that lists the slots of a name lists them as before.
        var memberIndexes = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < members.Count; i++) memberIndexes.TryAdd(members[i].ClrName, i);
        var bindable = new Dictionary<string, List<PropertySlot>>(StringComparer.OrdinalIgnoreCase);
        var bindableExact = new Dictionary<string, PropertySlot>(StringComparer.Ordinal);
        foreach (var slot in slots)
        {
            if (slot.Inclusion != Inclusion.Excluded && !memberIndexes.ContainsKey(slot.Name)) continue;
            if (!bindable.TryGetValue(slot.Name, out var sameName)) bindable.Add(slot.Name, sameName = new List<PropertySlot>());
            sameName.Add(slot);
            bindableExact.TryAdd(slot.Name, slot);
        }
        var noSlots = new List<PropertySlot>();
        var boundMembers = new HashSet<int>();
        foreach (var parameter in chosen.Parameters)
        {
            if (parameter.RefKind != RefKind.None)
                return Fail(sized, $"the constructor parameter '{parameter.Name}' is passed by reference ({parameter.RefKind})");
            var parameterType = Admit(parameter.Type, parameter.Locations.FirstOrDefault(), sized.Display + "(" + parameter.Name + ")");
            if (parameter.Type is IPointerTypeSymbol or IFunctionPointerTypeSymbol || parameter.Type.IsRefLikeType)
                return Fail(sized, $"the constructor parameter '{parameter.Name}' has a type that a local of the generated reader cannot hold ({parameterType.Display})");
            // A parameter binds to a slot by name: the slot of exactly that name, else the one slot whose name differs from it
            // only in case. A slot binds when it is serialized (a member exists for it) or excluded (the argument is a default).
            var candidates = bindable.TryGetValue(parameter.Name, out var sameName) ? sameName : noSlots;
            var bound = bindableExact.TryGetValue(parameter.Name, out var exact) ? exact : candidates.Count == 1 ? candidates[0] : null;
            if (bound is null)
                return Fail(sized, candidates.Count == 0
                    ? $"the constructor parameter '{parameter.Name}' matches no serialized property"
                    : $"the constructor parameter '{parameter.Name}' matches several properties that differ only in case ({string.Join(", ", candidates.Select(c => c.Name))})");
            var index = bound.Inclusion == Inclusion.Excluded ? -1 : memberIndexes[bound.Name];
            if (index >= 0)
            {
                var slotType = Admit(bound.Root.Type, parameter.Locations.FirstOrDefault(), sized.Display + "." + bound.Name);
                if (!SymbolEqualityComparer.Default.Equals(slotType.Type, parameterType.Type))
                    return Fail(sized, $"the constructor parameter '{parameter.Name}' does not have the type of its property");
                if (!boundMembers.Add(index))
                    return Fail(sized, $"more than one constructor parameter binds to the property '{bound.Name}'");
                members[index] = members[index] with { Assign = Assign.Constructor };
            }
            arguments.Add(new ArgumentShape(parameterType.Display, index, DefaultValue(parameter, parameterType)));
        }
        return true;
    }

    // What the object initializer sets. An init-only member always; a `required` member, property or field, anywhere along
    // the base chain, unless the chosen constructor carries [SetsRequiredMembers]: from its read local when one is read for
    // it, else default. The set is computed from the type, not from the members that are serialized, so a required member
    // that is ignored or not serialized is still set and the generated code compiles.
    private static List<InitShape> Initializers(INamedTypeSymbol type, IMethodSymbol chosen, List<MemberShape> members)
    {
        var required = chosen.GetAttributes().Any(a => Is(a, SetsRequiredMembers))
            ? new HashSet<string>(StringComparer.Ordinal)
            : RequiredNames(type);
        var result = new List<InitShape>();
        for (var i = 0; i < members.Count; i++)
            if (members[i].Assign == Assign.Init || members[i].Assign != Assign.None && required.Contains(members[i].ClrName))
                result.Add(new InitShape(members[i].ClrName, i));
        var listed = new HashSet<string>(result.Select(r => r.ClrName), StringComparer.Ordinal);
        result.AddRange(required.Where(name => !listed.Contains(name)).OrderBy(n => n, StringComparer.Ordinal)
            .Select(name => new InitShape(name, -1)));
        return result;
    }

    private static HashSet<string> RequiredNames(INamedTypeSymbol type)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        for (var current = type; current is not null && current.SpecialType != SpecialType.System_Object
             && current.SpecialType != SpecialType.System_ValueType; current = current.BaseType)
            foreach (var member in current.GetMembers())
                if (!member.IsStatic && member is IPropertySymbol { IsRequired: true } or IFieldSymbol { IsRequired: true })
                    names.Add(member.Name);
        return names;
    }

    private bool Fail(Sized type, string reason)
    {
        Report(JsonLiteDiagnostics.NoConstructor, type.Type.Locations.FirstOrDefault(), type.Display, reason);
        return false;
    }

    private static bool IsCopyConstructor(INamedTypeSymbol type, IMethodSymbol constructor) =>
        type.IsRecord && constructor.Parameters.Length == 1
        && SymbolEqualityComparer.Default.Equals(constructor.Parameters[0].Type, type);

    private string? DefaultValue(IParameterSymbol parameter, Sized parameterType)
    {
        if (!parameter.HasExplicitDefaultValue) return null;
        var value = parameter.ExplicitDefaultValue;
        if (value is null) return "default";
        var literal = value switch
        {
            string s => SymbolDisplay.FormatLiteral(s, true),
            char c => SymbolDisplay.FormatLiteral(c, true),
            bool b => b ? "true" : "false",
            float f => float.IsFinite(f) ? f.ToString("R", CultureInfo.InvariantCulture) + "F" : NonFinite(f, "float"),
            double d => double.IsFinite(d) ? d.ToString("R", CultureInfo.InvariantCulture) + "D" : NonFinite(d, "double"),
            decimal m => m.ToString(CultureInfo.InvariantCulture) + "M",
            _ => ((IFormattable)value).ToString(null, CultureInfo.InvariantCulture),
        };
        if (value is string or bool) return literal;
        var target = parameterType.Type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } n2
            ? Admit(n2.TypeArguments[0], parameter.Locations.FirstOrDefault(), parameter.Name) : parameterType;
        return "(" + target.Display + ")(" + literal + ")";
    }

    // NaN and the infinities have no literal: they are constants of the type, written with its keyword so that no type or
    // namespace of the user can capture the name. A finite value keeps its round-trip text and suffix; negative zero is
    // "-0", the constant -0.0, which keeps its sign.
    private static string NonFinite(double value, string keyword) =>
        keyword + (double.IsNaN(value) ? ".NaN" : value > 0 ? ".PositiveInfinity" : ".NegativeInfinity");

    private TypeShape? EnumShape(Sized sized, string id, bool asString, Location? site)
    {
        var type = (INamedTypeSymbol)sized.Type;
        var display = sized.Display;
        var underlying = type.EnumUnderlyingType!;
        if (asString && type.GetAttributes().Any(a => Is(a, "System.FlagsAttribute")))
        {
            Report(JsonLiteDiagnostics.FlagsStringEnum, site ?? type.Locations.FirstOrDefault(), display);
            return null;
        }
        var members = new List<EnumMemberShape>();
        var values = new HashSet<string>(StringComparer.Ordinal);
        foreach (var field in type.GetMembers().OfType<IFieldSymbol>())
        {
            if (!field.HasConstantValue) continue;
            var value = Convert.ToString(field.ConstantValue, CultureInfo.InvariantCulture)!;
            var name = field.Name;
            if (First(field.GetAttributes(), options.EnumMemberNameAttributes, a => AttributeArguments.FirstString(a) is not null) is { } renamed)
                name = AttributeArguments.FirstString(renamed)!;
            if (values.Add(value)) members.Add(new EnumMemberShape(field.Name, name, value));
        }
        return Shape(id, sized, ShapeKind.Enum) with
        {
            EnumMembers = new Seq<EnumMemberShape>(members), EnumAsString = asString, EnumUnderlying = Admit(underlying, site, display).Display,
        };
    }

    private static TypeShape Shape(string id, Sized type, ShapeKind kind) => new(
        id, type.Display, kind, type.Type.IsReferenceType, "", default, default, default, default, false, "", "", "", false);

    private TypeShape? Unsupported(Sized type, Location? site, string via, string reason)
    {
        diagnostics.Add(Diagnostic.Create(JsonLiteDiagnostics.UnsupportedType, Source(site ?? type.Type.Locations.FirstOrDefault()),
            type.Display, via, reason));
        return null;
    }

    // The ignore kind a declaration's own attributes give it, or null when it carries none: no ignore attribute, or one
    // whose Condition cannot be read or is not a condition json.lite knows, which is reported.
    private IgnoreKind? Ignore(ImmutableArray<AttributeData> attributes, IPropertySymbol property, string owner)
    {
        var attribute = First(attributes, options.IgnoreAttributes);
        if (attribute is null) return null;
        // The condition is the named Condition when there is one, else a lone enum constructor argument; an attribute with
        // neither (no argument, or any other constructor argument such as a params array) ignores the member always.
        var named = attribute.NamedArguments.FirstOrDefault(a => a.Key == "Condition");
        TypedConstant condition;
        if (named.Key is not null) condition = named.Value;
        else if (attribute.ConstructorArguments.Length == 1 && attribute.ConstructorArguments[0].Kind == TypedConstantKind.Enum)
            condition = attribute.ConstructorArguments[0];
        else return IgnoreKind.Always;
        // A Condition that cannot be read (an array, a value that did not resolve, a null) is no JsonIgnoreCondition. Like
        // any condition json.lite does not know it is reported and the member is kept (a consumer's schema reads the same
        // attributes and keeps it too); a Condition that is written, whatever it is, never passes for "no condition".
        if (!AttributeArguments.TryRead<object>(condition, out var value))
        {
            Report(JsonLiteDiagnostics.UnsupportedAttribute, property.Locations.FirstOrDefault(), "Condition = " + condition.Kind, owner + "." + property.Name);
            return null;
        }
        // Matched by the constant against the four conditions json.lite knows; another name for the same value (an alias
        // declared first) does not hide one of them.
        var text = condition.Type!.GetMembers().OfType<IFieldSymbol>()
            .FirstOrDefault(f => (f.Name is "Always" or "Never" or "WhenWritingNull" or "WhenWritingDefault") && Equals(f.ConstantValue, value))?.Name;
        switch (text)
        {
            case "Always": return IgnoreKind.Always;
            case "Never": return IgnoreKind.Never;
            case "WhenWritingNull": return IgnoreKind.WhenWritingNull;
            case "WhenWritingDefault": return IgnoreKind.WhenWritingDefault;
            default:
                Report(JsonLiteDiagnostics.UnsupportedAttribute, property.Locations.FirstOrDefault(), "Condition = " + text, owner + "." + property.Name);
                return null;
        }
    }

    private string JsonName(IPropertySymbol property, ImmutableArray<AttributeData> attributes)
    {
        if (First(attributes, options.NameAttributes, a => AttributeArguments.FirstString(a) is not null) is { } named)
            return AttributeArguments.FirstString(named)!;
        return options.Naming == JsonLiteNaming.CamelCase ? CamelCase.Convert(property.Name) : property.Name;
    }

    private bool MarksStringEnum(ImmutableArray<AttributeData> attributes)
    {
        foreach (var attribute in attributes)
        {
            if (options.StringEnumAttributes.Any(n => Is(attribute, n))) return true;
            if (options.HonorJsonConverterAttribute && Is(attribute, JsonConverterAttribute)
                && AttributeArguments.TryRead<INamedTypeSymbol>(attribute.ConstructorArguments.FirstOrDefault(), out var converter)
                && MetadataName(converter.OriginalDefinition) is StringEnumConverter or StringEnumConverter + "`1")
                return true;
        }
        return false;
    }

    private void CheckUnsupportedAttributes(Location? location, ImmutableArray<AttributeData> attributes, string owner)
    {
        foreach (var attribute in attributes)
        {
            if (attribute.AttributeClass is null) continue;
            var name = MetadataName(attribute.AttributeClass);
            if (UnsupportedAttributes.Contains(name)) Report(JsonLiteDiagnostics.UnsupportedAttribute, location, name, owner);
            else if (name == JsonConverterAttribute && options.HonorJsonConverterAttribute && !MarksStringEnum(ImmutableArray.Create(attribute)))
                Report(JsonLiteDiagnostics.UnsupportedAttribute, location, "a [JsonConverter] other than the string enum converter", owner);
        }
    }

    private JsonLiteAdapter? Adapter(INamedTypeSymbol type) =>
        options.Adapters.Count > 0 && options.Adapters.TryGetValue(MetadataName(type.OriginalDefinition), out var adapter) ? adapter : null;

    private static string? Primitive(ITypeSymbol type)
    {
        switch (type.SpecialType)
        {
            case SpecialType.System_String: return "String";
            case SpecialType.System_Boolean: return "Boolean";
            case SpecialType.System_Char: return "Char";
            case SpecialType.System_Byte: return "Byte";
            case SpecialType.System_SByte: return "SByte";
            case SpecialType.System_Int16: return "Int16";
            case SpecialType.System_UInt16: return "UInt16";
            case SpecialType.System_Int32: return "Int32";
            case SpecialType.System_UInt32: return "UInt32";
            case SpecialType.System_Int64: return "Int64";
            case SpecialType.System_UInt64: return "UInt64";
            case SpecialType.System_Single: return "Single";
            case SpecialType.System_Double: return "Double";
            case SpecialType.System_Decimal: return "Decimal";
            case SpecialType.System_DateTime: return "DateTime";
        }
        return MetadataName(type) switch
        {
            "System.Guid" => "Guid",
            "System.DateTimeOffset" => "DateTimeOffset",
            "System.DateOnly" => "DateOnly",
            "System.TimeOnly" => "TimeOnly",
            "System.TimeSpan" => "TimeSpan",
            "System.Text.Json.JsonElement" => "Element",
            "Neemle.JsonLite.JsonLiteValue" => "Dynamic",
            _ => null,
        };
    }

    private static bool IsNullableOf(ITypeSymbol type, out ITypeSymbol underlying)
    {
        if (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } n)
        {
            underlying = n.TypeArguments[0];
            return true;
        }
        underlying = type;
        return false;
    }

    private static bool IsFramework(ITypeSymbol type) => MetadataName(type).StartsWith("System.", StringComparison.Ordinal);

    private static bool CanBeNull(ITypeSymbol type) => type.IsReferenceType || IsNullableOf(type, out _);

    private static bool ContainsTypeParameter(ITypeSymbol type) => type switch
    {
        ITypeParameterSymbol => true,
        IArrayTypeSymbol a => ContainsTypeParameter(a.ElementType),
        INamedTypeSymbol n => n.IsUnboundGenericType || n.TypeArguments.Any(ContainsTypeParameter)
            || (n.ContainingType is { } c && ContainsTypeParameter(c)),
        _ => false,
    };

    internal static ITypeSymbol Strip(ITypeSymbol type) =>
        type.IsReferenceType ? type.WithNullableAnnotation(NullableAnnotation.NotAnnotated) : type;

    internal static string MetadataName(ITypeSymbol type)
    {
        var parts = new Stack<string>();
        ISymbol? current = type;
        while (current is INamedTypeSymbol t)
        {
            parts.Push(t.MetadataName);
            current = t.ContainingType is { } outer ? outer : t.ContainingNamespace;
            if (current is INamedTypeSymbol) parts.Push("+");
        }
        var names = new List<string>();
        for (var ns = current as INamespaceSymbol; ns is { IsGlobalNamespace: false }; ns = ns.ContainingNamespace) names.Insert(0, ns.Name);
        return (names.Count == 0 ? "" : string.Join(".", names) + ".") + string.Concat(parts);
    }

    // A member whose JSON name an earlier [JsonIgnore] member already holds takes that member's place in the order, as
    // System.Text.Json replaces an ignored property in its slot.
    private static void TakeIgnoredSlots(List<(string JsonName, int Member)> entries, List<MemberShape> members)
    {
        var placed = new List<int>();
        var slots = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (name, member) in entries)
        {
            if (member < 0)
            {
                if (!slots.ContainsKey(name))
                {
                    slots[name] = placed.Count;
                    placed.Add(-1);
                }
            }
            else if (slots.TryGetValue(name, out var slot) && placed[slot] == -1) placed[slot] = member;
            else placed.Add(member);
        }
        var order = placed.Where(i => i >= 0).ToList();
        if (order.SequenceEqual(Enumerable.Range(0, members.Count))) return;
        var reordered = order.Select(i => members[i]).ToList();
        members.Clear();
        members.AddRange(reordered);
    }

    // [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)] on the type itself, as System.Text.Json reads it.
    private static bool DisallowsUnmapped(INamedTypeSymbol type) =>
        type.GetAttributes().Any(a => Is(a, JsonLiteDisallowUnmapped) || Is(a, JsonUnmappedMemberHandlingAttribute)
            && AttributeArguments.TryRead<int>(a.ConstructorArguments.FirstOrDefault(), out var handling) && handling == 1);

    // The first attribute present whose name comes earliest in names: the order of an option list is its precedence.
    private static AttributeData? First(ImmutableArray<AttributeData> attributes, ImmutableArray<string> names,
        Func<AttributeData, bool>? usable = null)
    {
        foreach (var name in names)
            foreach (var attribute in attributes)
                if (Is(attribute, name) && (usable is null || usable(attribute))) return attribute;
        return null;
    }

    // MetadataName of a missing attribute class is "", which matches no name.
    private static bool Is(AttributeData attribute, string metadataName) => MetadataName(attribute.AttributeClass!) == metadataName;

    private void Report(DiagnosticDescriptor descriptor, Location? location, params object[] args) =>
        diagnostics.Add(Diagnostic.Create(descriptor, Source(location), args));

    private static Location Source(Location? location) => location is { IsInSource: true } ? location : Location.None;

    internal static string Mangle(string display, bool enumAsString)
    {
        var text = display.StartsWith("global::", StringComparison.Ordinal) ? display.Substring(8) : display;
        var builder = new StringBuilder();
        var underscore = false;
        foreach (var ch in text)
        {
            if (ch < 128 && char.IsLetterOrDigit(ch))
            {
                builder.Append(ch);
                underscore = false;
            }
            else if (!underscore)
            {
                builder.Append('_');
                underscore = true;
            }
        }
        var name = builder.ToString().Trim('_');
        if (name.Length > 48) name = name.Substring(name.Length - 48).TrimStart('_');
        var hash = 2166136261u;
        foreach (var ch in display + (enumAsString ? "|s" : ""))
            hash = unchecked((hash ^ ch) * 16777619u);
        return name + "_" + hash.ToString("x8", CultureInfo.InvariantCulture);
    }
}
