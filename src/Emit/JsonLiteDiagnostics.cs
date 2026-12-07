using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace Neemle.JsonLite.Emit;

public static class JsonLiteDiagnostics
{
    private const string Category = "JsonLite";

    public static readonly DiagnosticDescriptor UnsupportedType = new(
        "JSONLITE001", "Type not supported",
        "json.lite does not serialize '{0}' (reached through {1}): {2}",
        Category, DiagnosticSeverity.Error, true);

    public static readonly DiagnosticDescriptor Inaccessible = new(
        "JSONLITE002", "Type or member not accessible",
        "json.lite cannot reach '{0}' from the generated codecs: {1}",
        Category, DiagnosticSeverity.Error, true);

    public static readonly DiagnosticDescriptor NoConstructor = new(
        "JSONLITE003", "No usable constructor",
        "json.lite cannot construct '{0}': {1}",
        Category, DiagnosticSeverity.Error, true);

    public static readonly DiagnosticDescriptor UnsupportedAttribute = new(
        "JSONLITE004", "Attribute not supported",
        "json.lite does not support '{0}' on '{1}'",
        Category, DiagnosticSeverity.Error, true);

    public static readonly DiagnosticDescriptor FlagsStringEnum = new(
        "JSONLITE005", "Flags enum written as a string",
        "json.lite does not write the [Flags] enum '{0}' as a string; use the number style for it",
        Category, DiagnosticSeverity.Error, true);

    public static readonly DiagnosticDescriptor DuplicateName = new(
        "JSONLITE006", "Two members share a JSON name",
        "'{0}' has two members named '{1}' in JSON",
        Category, DiagnosticSeverity.Error, true);

    public static readonly DiagnosticDescriptor InvalidRoot = new(
        "JSONLITE007", "Root not usable",
        "'{0}' cannot be a json.lite root: {1}",
        Category, DiagnosticSeverity.Error, true);

    public static readonly DiagnosticDescriptor InvalidBuildProperty = new(
        "JSONLITE008", "Build property value not recognised",
        "The build property {0} has the value '{1}', which json.lite does not recognise; expected {2}",
        Category, DiagnosticSeverity.Error, true);

    public static readonly DiagnosticDescriptor RequiredUnassignable = new(
        "JSONLITE009", "Required member cannot be assigned",
        "'{0}.{1}' is required but json.lite cannot assign it: it has no public setter or init accessor and no constructor parameter binds it",
        Category, DiagnosticSeverity.Error, true);

    public static ImmutableArray<DiagnosticDescriptor> All { get; } = ImmutableArray.Create(
        UnsupportedType, Inaccessible, NoConstructor, UnsupportedAttribute, FlagsStringEnum, DuplicateName, InvalidRoot,
        InvalidBuildProperty, RequiredUnassignable);
}
