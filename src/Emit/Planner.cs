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

internal sealed class Planner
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

    private static readonly SymbolDisplayFormat Format = SymbolDisplayFormat.FullyQualifiedFormat
        .WithMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers | SymbolDisplayMiscellaneousOptions.UseSpecialTypes);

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

    // How far the walk may descend (System.Text.Json's reader stops at the same depth) and how many parts a closed type may
    // have. A generic type that holds itself with a growing argument (Node<T> holding Node<List<T>>) is a new closed type at
    // every level, so the cycle guard below never meets one twice: these two limits end such a walk, whatever its shape.
    private const int MaxDepth = 64;
    private const int MaxParts = 256;
    private const int ShownCharacters = 64;

    private readonly Compilation compilation;
    private readonly JsonLiteEmitOptions options;
    private readonly CancellationToken cancellation;
    private readonly Dictionary<string, TypeShape?> shapes = new(StringComparer.Ordinal);
    private readonly List<Diagnostic> diagnostics = new();
    private readonly HashSet<string> registered = new(StringComparer.Ordinal);
    private readonly HashSet<string> building = new(StringComparer.Ordinal);
    private bool stopped;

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
        foreach (var root in roots)
        {
            cancellation.ThrowIfCancellationRequested();
            if (planner.stopped) break;
            planner.Root(root);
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
        // JsonLiteEmitter.Plan takes any type symbol, so a root may be a constructed type far larger than its source text (a
        // base type of a chain of generic bases): it is measured before anything walks or formats it.
        if (Exceeds(root))
        {
            Stop(root, root.Locations.FirstOrDefault(), "a root");
            return;
        }
        if (ContainsTypeParameter(root))
        {
            Report(JsonLiteDiagnostics.InvalidRoot, root, Display(root), "it is an open generic type; name a closed one such as typeof(Box<int>)");
            return;
        }
        var id = Visit(root, false, root.Locations.FirstOrDefault(), "a root");
        if (id is null) return;
        registered.Add(id);
    }

    private string? Visit(ITypeSymbol type, bool stringEnum, Location? site, string via)
    {
        cancellation.ThrowIfCancellationRequested();
        type = Strip(type);
        if (Exceeds(type)) return Stop(type, site, via);
        var display = Display(type);
        var enumAsString = false;
        if (type.TypeKind == TypeKind.Enum || IsNullableOf(type, out var inner) && inner.TypeKind == TypeKind.Enum)
        {
            var enumType = type.TypeKind == TypeKind.Enum ? type : ((INamedTypeSymbol)type).TypeArguments[0];
            enumAsString = stringEnum || options.EnumStyle == JsonLiteEnumStyle.String || MarksStringEnum(enumType.GetAttributes());
        }
        var key = display + (enumAsString ? "|s" : "");
        var id = Mangle(display, enumAsString);
        if (building.Contains(key)) return id;
        if (shapes.TryGetValue(key, out var known)) return known?.Id;
        // After the two lookups: a type already being built, or already planned, needs no descent however deep the walk is.
        if (building.Count >= MaxDepth) return Stop(type, site, via);
        building.Add(key);
        var shape = Build(type, id, display, enumAsString, site, via);
        building.Remove(key);
        shapes[key] = shape;
        if (shape is not null && shape.Kind is ShapeKind.Object or ShapeKind.Enum)
        {
            var typeLevelString = shape.Kind != ShapeKind.Enum
                || options.EnumStyle == JsonLiteEnumStyle.String || MarksStringEnum(type.GetAttributes());
            if (shape.Kind == ShapeKind.Object || typeLevelString == enumAsString) registered.Add(id);
        }
        return shape?.Id;
    }

    // The plan is an error plan from here on (the build fails on it), so the walk ends for good: every object it was inside
    // returns without a shape, no later member or root is looked at, and no shape cut where the walk stood is cached for
    // a later root to read.
    private string? Stop(ITypeSymbol type, Location? site, string via)
    {
        stopped = true;
        Report(JsonLiteDiagnostics.UnsupportedType, site, Shown(Brief(type)), Shown(via),
            $"the type graph is nested more than {MaxDepth} types deep or has a type of more than {MaxParts} parts; an expanding generic "
            + $"type (Node<T> holding Node<List<T>>) is a new closed type at every level and never ends. Planning stops here (names are cut to {ShownCharacters} characters)");
        return null;
    }

    // A name for the rejected type that is not built from the whole type: the type may be exponentially larger than its source
    // (a base type or an inherited member type is an argument substituted along a chain), and formatting it whole is the very
    // work the part limit is there to avoid. A generic type is named by its definition, an array by its element's.
    private static string Brief(ITypeSymbol type) => type switch
    {
        IArrayTypeSymbol array => Brief(array.ElementType) + "[]",
        INamedTypeSymbol named => named.OriginalDefinition.ToDisplayString(Format),
        _ => type.TypeKind.ToString(),
    };

    private static string Shown(string text) => new(text.Take(ShownCharacters).ToArray());

    // The number of parts of a type (itself, its type arguments, its element or pointed-at type, a function pointer's
    // signature and its containing types) is counted with an early exit: the display of a type that doubles at every level must not be built before it is known to be small.
    private static bool Exceeds(ITypeSymbol type)
    {
        var pending = new Stack<ITypeSymbol>();
        pending.Push(type);
        var count = 0;
        while (pending.Count > 0)
        {
            var part = pending.Pop();
            if (++count > MaxParts) return true;
            if (part is IArrayTypeSymbol array) pending.Push(array.ElementType);
            else if (part is IPointerTypeSymbol pointer) pending.Push(pointer.PointedAtType);
            else if (part is IFunctionPointerTypeSymbol function)
            {
                pending.Push(function.Signature.ReturnType);
                foreach (var parameter in function.Signature.Parameters) pending.Push(parameter.Type);
            }
            else if (part is INamedTypeSymbol named)
            {
                foreach (var argument in named.TypeArguments) pending.Push(argument);
                if (named.ContainingType is { } outer) pending.Push(outer);
            }
        }
        return false;
    }

    private TypeShape? Build(ITypeSymbol type, string id, string display, bool enumAsString, Location? site, string via)
    {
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
                if (Visit(argument, false, site, display) is { } argId) args.Add(argId);
                else return null;
            return Shape(id, display, ShapeKind.Adapter, type) with
            {
                Arguments = new Seq<string>(args), AdapterWrite = adapter.WriteMethod, AdapterRead = adapter.ReadMethod,
            };
        }
        if (Primitive(type) is { } primitive)
            return Shape(id, display, ShapeKind.Primitive, type) with { Primitive = primitive };
        if (IsNullableOf(type, out var underlying))
            return Visit(underlying, enumAsString, site, via) is { } u
                ? Shape(id, display, ShapeKind.Nullable, type) with { Arguments = new Seq<string>(new[] { u }) }
                : null;
        if (type.TypeKind == TypeKind.Enum)
            return EnumShape((INamedTypeSymbol)type, id, display, enumAsString, site);
        if (type is IArrayTypeSymbol array)
        {
            if (array.Rank != 1) return Unsupported(type, site, via, "only single-dimension arrays are supported");
            if (array.ElementType.SpecialType == SpecialType.System_Byte)
                return Unsupported(type, site, via, "System.Text.Json writes byte[] as a base64 string, which json.lite does not write; use List<byte> for an array of numbers or an adapter");
            return Visit(array.ElementType, false, site, display) is { } e
                ? Shape(id, display, ShapeKind.Array, type) with { Arguments = new Seq<string>(new[] { e }) }
                : null;
        }
        if (type is INamedTypeSymbol generic && generic.IsGenericType)
        {
            var definition = MetadataName(generic.OriginalDefinition);
            if (ListDefinitions.Contains(definition))
                return Visit(generic.TypeArguments[0], false, site, display) is { } e
                    ? Shape(id, display, ShapeKind.List, type) with { Arguments = new Seq<string>(new[] { e }) }
                    : null;
            if (DictionaryDefinitions.Contains(definition))
            {
                if (generic.TypeArguments[0].SpecialType != SpecialType.System_String)
                    return Unsupported(type, site, via, "dictionary keys must be strings");
                return Visit(generic.TypeArguments[1], false, site, display) is { } v
                    ? Shape(id, display, ShapeKind.Dictionary, type) with { Arguments = new Seq<string>(new[] { v }) }
                    : null;
            }
        }
        if (type.SpecialType == SpecialType.System_Object)
            return Unsupported(type, site, via, "object has no shape to write; use JsonLiteValue for arbitrary JSON");
        if (type.TypeKind == TypeKind.Interface)
            return Unsupported(type, site, via, "an interface is not expanded; use a concrete type or an adapter");
        if (type.TypeKind == TypeKind.Delegate)
            return Unsupported(type, site, via, "a delegate is not data");
        // Enums, arrays, interfaces and delegates are settled above; what is left besides a class or a struct (a pointer,
        // a function pointer, dynamic, an unresolved type) has no shape.
        if (type.TypeKind is not (TypeKind.Class or TypeKind.Struct))
            return Unsupported(type, site, via, "the type has no JSON shape");
        if (type.IsAbstract)
            return Unsupported(type, site, via, "an abstract type is not expanded; use a concrete type or an adapter");
        if (type is INamedTypeSymbol { IsTupleType: true })
            return Unsupported(type, site, via, "tuples are not supported; use a record");
        if (type.IsStatic || type.IsRefLikeType)
            return Unsupported(type, site, via, "the type has no JSON shape");
        if (IsFramework(type))
            return Unsupported(type, site, via, "a framework type is not expanded into its properties; use a supported type or an adapter");
        return ObjectShape((INamedTypeSymbol)type, id, display, site);
    }

    private TypeShape? ObjectShape(INamedTypeSymbol type, string id, string display, Location? site)
    {
        CheckUnsupportedAttributes(type, type.GetAttributes(), display);
        var members = new List<MemberShape>();
        var symbols = new List<IPropertySymbol>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var ignored = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var ignoredRequired = new List<string>();
        var entries = new List<(string JsonName, int Member)>();
        for (var current = type; current is not null && current.SpecialType != SpecialType.System_Object
             && current.SpecialType != SpecialType.System_ValueType; current = current.BaseType)
        {
            foreach (var property in current.GetMembers().OfType<IPropertySymbol>())
            {
                if (property.IsStatic || property.IsIndexer || property.DeclaredAccessibility != Accessibility.Public) continue;
                // A name already claimed by a member nearer the most derived type (or hidden by a `new` one) is settled. An
                // override is otherwise planned through the virtual member it overrides, so only an ignore attribute on the
                // override itself decides here: the codec reads and writes through that member, and must leave out what its
                // override leaves out.
                if (property.IsOverride ? seen.Contains(property.Name) : !seen.Add(property.Name)) continue;
                var attributes = property.GetAttributes();
                var ignore = Ignore(attributes, property, display);
                if (property.IsOverride)
                {
                    if (ignore != IgnoreKind.Always) continue;
                    seen.Add(property.Name);
                }
                if (ignore == IgnoreKind.Always)
                {
                    ignored.Add(property.Name);
                    if (property.IsRequired) ignoredRequired.Add(property.Name);
                    entries.Add((JsonName(property, attributes), -1));
                    continue;
                }
                var getter = property.GetMethod is { DeclaredAccessibility: Accessibility.Public };
                var setter = property.SetMethod is { DeclaredAccessibility: Accessibility.Public };
                if (!getter && !setter) continue;
                if (!getter)
                {
                    // Not reached through Visit, and an inherited member's type is the base type's argument substituted along the
                    // base chain, which can be far larger than any type that was visited: the part limit holds here as well.
                    if (Exceeds(property.Type))
                    {
                        Stop(property.Type, property.Locations.FirstOrDefault(), display + "." + property.Name);
                        return null;
                    }
                    Report(JsonLiteDiagnostics.UnsupportedType, property, Display(property.Type), display + "." + property.Name,
                        "a member with a setter and no public getter is not supported");
                    continue;
                }
                CheckUnsupportedAttributes(property, attributes, display + "." + property.Name);
                var memberString = MarksStringEnum(attributes);
                var typeId = Visit(property.Type, memberString, property.Locations.FirstOrDefault(), display + "." + property.Name);
                if (stopped) return null;
                if (typeId is null) continue;
                var assign = !setter ? Assign.None : property.SetMethod!.IsInitOnly ? Assign.Init : Assign.Setter;
                var whenNotNull = ignore == IgnoreKind.WhenWritingNull && CanBeNull(property.Type);
                members.Add(new MemberShape(property.Name, JsonName(property, attributes), typeId, Display(Strip(property.Type)),
                    assign, property.IsRequired || attributes.Any(a => Is(a, JsonLiteRequired) || Is(a, JsonRequiredAttribute)), whenNotNull,
                    property.IsRequired, ignore == IgnoreKind.WhenWritingDefault));
                symbols.Add(property);
                entries.Add((members[members.Count - 1].JsonName, members.Count - 1));
            }
        }
        TakeIgnoredSlots(entries, members, symbols);
        var duplicates = members.GroupBy(m => m.JsonName, StringComparer.Ordinal).Where(g => g.Count() > 1);
        foreach (var duplicate in duplicates)
            Report(JsonLiteDiagnostics.DuplicateName, type, display, duplicate.Key);
        if (!Constructor(type, display, members, symbols, ignored, ignoredRequired, site, out var parameters)) return null;
        return Shape(id, display, ShapeKind.Object, type) with
        {
            Members = new Seq<MemberShape>(members), Parameters = new Seq<ParameterShape>(parameters),
            DisallowUnmapped = DisallowsUnmapped(type), IgnoredRequired = new Seq<string>(ignoredRequired),
        };
    }

    private bool Constructor(INamedTypeSymbol type, string display, List<MemberShape> members, List<IPropertySymbol> symbols,
        HashSet<string> ignored, List<string> ignoredRequired, Location? site, out List<ParameterShape> parameters)
    {
        parameters = new List<ParameterShape>();
        var constructors = type.InstanceConstructors.Where(c => !c.IsImplicitlyDeclared || c.Parameters.Length == 0).ToList();
        var marked = constructors.Where(c => c.GetAttributes().Any(a => Is(a, JsonLiteConstructor) || Is(a, JsonConstructorAttribute))).ToList();
        IMethodSymbol? chosen;
        if (marked.Count > 1)
            return Fail(type, display, "more than one constructor carries [JsonLiteConstructor] or [JsonConstructor]");
        if (marked.Count == 1) chosen = marked[0];
        else
        {
            var visible = constructors.Where(c => c.DeclaredAccessibility == Accessibility.Public && !IsCopyConstructor(type, c)).ToList();
            // A struct always has a public parameterless constructor (an implicit one when it declares none), except in code
            // C# refuses; then it is read like a class.
            chosen = visible.FirstOrDefault(c => c.Parameters.Length == 0);
            if (chosen is null)
            {
                if (visible.Count != 1)
                    return Fail(type, display, visible.Count == 0
                        ? "it has no public constructor"
                        : "it has several public constructors and none without parameters; mark one with [JsonLiteConstructor]");
                chosen = visible[0];
            }
        }
        if (!compilation.IsSymbolAccessibleWithin(chosen, compilation.Assembly))
            return Fail(type, display, "the chosen constructor is not accessible to this assembly");
        // A constructor that sets the required members leaves nothing for the initializer to set, ignored or not.
        if (chosen.GetAttributes().Any(a => Is(a, SetsRequiredMembers))) ignoredRequired.Clear();
        foreach (var parameter in chosen.Parameters)
        {
            var index = symbols.FindIndex(p => string.Equals(p.Name, parameter.Name, StringComparison.OrdinalIgnoreCase));
            if (index < 0 && ignored.Contains(parameter.Name))
            {
                // Typed, so the call still selects the chosen constructor among overloads; an explicit null or default is the
                // untyped `default` that DefaultValue writes, and takes the parameter's type too.
                var value = DefaultValue(parameter);
                parameters.Add(new ParameterShape(-1, value is null or "default" ? "default(" + Display(parameter.Type) + ")!" : value));
                continue;
            }
            if (index < 0)
                return Fail(type, display, $"the constructor parameter '{parameter.Name}' matches no serialized property");
            if (!SymbolEqualityComparer.Default.Equals(Strip(symbols[index].Type), Strip(parameter.Type)))
                return Fail(type, display, $"the constructor parameter '{parameter.Name}' does not have the type of its property");
            members[index] = members[index] with { Assign = Assign.Constructor };
            parameters.Add(new ParameterShape(index, DefaultValue(parameter)));
        }
        return true;
    }

    private bool Fail(INamedTypeSymbol type, string display, string reason)
    {
        Report(JsonLiteDiagnostics.NoConstructor, type, display, reason);
        return false;
    }

    private static bool IsCopyConstructor(INamedTypeSymbol type, IMethodSymbol constructor) =>
        type.IsRecord && constructor.Parameters.Length == 1
        && SymbolEqualityComparer.Default.Equals(constructor.Parameters[0].Type, type);

    private static string? DefaultValue(IParameterSymbol parameter)
    {
        if (!parameter.HasExplicitDefaultValue) return null;
        var value = parameter.ExplicitDefaultValue;
        var type = Strip(parameter.Type);
        if (value is null) return "default";
        var literal = value switch
        {
            string s => SymbolDisplay.FormatLiteral(s, true),
            char c => SymbolDisplay.FormatLiteral(c, true),
            bool b => b ? "true" : "false",
            float f => f.ToString("R", CultureInfo.InvariantCulture) + "F",
            double d => d.ToString("R", CultureInfo.InvariantCulture) + "D",
            decimal m => m.ToString(CultureInfo.InvariantCulture) + "M",
            _ => ((IFormattable)value).ToString(null, CultureInfo.InvariantCulture),
        };
        var target = type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } n2
            ? n2.TypeArguments[0] : type;
        return value is string or bool ? literal : "(" + Display(target) + ")(" + literal + ")";
    }

    private TypeShape? EnumShape(INamedTypeSymbol type, string id, string display, bool asString, Location? site)
    {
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
            if (First(field.GetAttributes(), options.EnumMemberNameAttributes, a => a.ConstructorArguments.FirstOrDefault().Value is string) is { } renamed)
                name = (string)renamed.ConstructorArguments[0].Value!;
            if (values.Add(value)) members.Add(new EnumMemberShape(field.Name, name, value));
        }
        return Shape(id, display, ShapeKind.Enum, type) with
        {
            EnumMembers = new Seq<EnumMemberShape>(members), EnumAsString = asString, EnumUnderlying = Display(underlying),
        };
    }

    private static TypeShape Shape(string id, string display, ShapeKind kind, ITypeSymbol type) => new(
        id, display, kind, type.IsReferenceType, "", default, default, default, default, false, "", "", "", false);

    private TypeShape? Unsupported(ITypeSymbol type, Location? site, string via, string reason)
    {
        diagnostics.Add(Diagnostic.Create(JsonLiteDiagnostics.UnsupportedType, Source(site ?? type.Locations.FirstOrDefault()),
            Display(type), via, reason));
        return null;
    }

    private enum IgnoreKind
    {
        None,
        Always,
        WhenWritingNull,
        WhenWritingDefault,
    }

    private IgnoreKind Ignore(ImmutableArray<AttributeData> attributes, IPropertySymbol property, string owner)
    {
        var attribute = First(attributes, options.IgnoreAttributes);
        if (attribute is not null)
        {
            var named = attribute.NamedArguments.FirstOrDefault(a => a.Key == "Condition");
            var condition = named.Value;
            // A Condition written as an array, a type or a value that did not resolve is no JsonIgnoreCondition. It is
            // classified before anything reads it: TypedConstant.Value throws for an array, and a null of such a kind
            // must not pass for "no condition", which is an unconditional ignore. Like any condition json.lite does not
            // know it is reported, and the member is kept (a consumer's schema reads the same attributes and keeps it too).
            if (named.Key is not null && condition.Kind is not (TypedConstantKind.Enum or TypedConstantKind.Primitive))
            {
                Report(JsonLiteDiagnostics.UnsupportedAttribute, property, "Condition = " + condition.Kind, owner + "." + property.Name);
                return IgnoreKind.None;
            }
            if ((condition.IsNull || condition.Value is null) && attribute.ConstructorArguments.Length == 1
                && attribute.ConstructorArguments[0].Kind == TypedConstantKind.Enum)
                condition = attribute.ConstructorArguments[0];
            if (condition.IsNull || condition.Value is null) return IgnoreKind.Always;
            var text = condition.Type!.GetMembers().OfType<IFieldSymbol>().FirstOrDefault(f => Equals(f.ConstantValue, condition.Value))?.Name;
            switch (text)
            {
                case "Always": return IgnoreKind.Always;
                case "Never": return IgnoreKind.None;
                case "WhenWritingNull": return IgnoreKind.WhenWritingNull;
                case "WhenWritingDefault": return IgnoreKind.WhenWritingDefault;
                default:
                    Report(JsonLiteDiagnostics.UnsupportedAttribute, property, "Condition = " + text, owner + "." + property.Name);
                    return IgnoreKind.None;
            }
        }
        return IgnoreKind.None;
    }

    private string JsonName(IPropertySymbol property, ImmutableArray<AttributeData> attributes)
    {
        // The argument is read only when it is a primitive: TypedConstant.Value throws for an array (a params constructor).
        if (First(attributes, options.NameAttributes, a => a.ConstructorArguments.FirstOrDefault() is { Kind: TypedConstantKind.Primitive, Value: string }) is { } named)
            return (string)named.ConstructorArguments[0].Value!;
        return options.Naming == JsonLiteNaming.CamelCase ? CamelCase.Convert(property.Name) : property.Name;
    }

    private bool MarksStringEnum(ImmutableArray<AttributeData> attributes)
    {
        foreach (var attribute in attributes)
        {
            if (options.StringEnumAttributes.Any(n => Is(attribute, n))) return true;
            if (options.HonorJsonConverterAttribute && Is(attribute, JsonConverterAttribute)
                && attribute.ConstructorArguments.FirstOrDefault().Value is INamedTypeSymbol converter
                && MetadataName(converter.OriginalDefinition) is StringEnumConverter or StringEnumConverter + "`1")
                return true;
        }
        return false;
    }

    private void CheckUnsupportedAttributes(ISymbol symbol, ImmutableArray<AttributeData> attributes, string owner)
    {
        foreach (var attribute in attributes)
        {
            if (attribute.AttributeClass is null) continue;
            var name = MetadataName(attribute.AttributeClass);
            if (UnsupportedAttributes.Contains(name)) Report(JsonLiteDiagnostics.UnsupportedAttribute, symbol, name, owner);
            else if (name == JsonConverterAttribute && options.HonorJsonConverterAttribute && !MarksStringEnum(ImmutableArray.Create(attribute)))
                Report(JsonLiteDiagnostics.UnsupportedAttribute, symbol, "a [JsonConverter] other than the string enum converter", owner);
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

    internal static string Display(ITypeSymbol type) => Strip(type).ToDisplayString(Format);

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
        var ns = current is INamespaceSymbol { IsGlobalNamespace: false } namespaceSymbol ? namespaceSymbol.ToDisplayString() + "." : "";
        return ns + string.Concat(parts);
    }

    // A member whose JSON name an earlier [JsonIgnore] member already holds takes that member's place in the order, as
    // System.Text.Json replaces an ignored property in its slot.
    private static void TakeIgnoredSlots(List<(string JsonName, int Member)> entries, List<MemberShape> members,
        List<IPropertySymbol> symbols)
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
        var reorderedMembers = order.Select(i => members[i]).ToList();
        var reorderedSymbols = order.Select(i => symbols[i]).ToList();
        members.Clear();
        members.AddRange(reorderedMembers);
        symbols.Clear();
        symbols.AddRange(reorderedSymbols);
    }

    // [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)] on the type itself, as System.Text.Json reads it.
    private static bool DisallowsUnmapped(INamedTypeSymbol type) =>
        type.GetAttributes().Any(a => Is(a, JsonLiteDisallowUnmapped) || Is(a, JsonUnmappedMemberHandlingAttribute)
            && a.ConstructorArguments.FirstOrDefault().Value is int handling && handling == 1);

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

    private void Report(DiagnosticDescriptor descriptor, ISymbol symbol, params object[] args) =>
        diagnostics.Add(Diagnostic.Create(descriptor, Source(symbol.Locations.FirstOrDefault()), args));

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
