using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Neemle.JsonLite.Emit;

public enum JsonLiteNaming
{
    CamelCase,
    AsDeclared,
}

public enum JsonLiteEnumStyle
{
    Number,
    String,
}

public sealed record JsonLiteAdapter(string WriteMethod, string ReadMethod);

public sealed class JsonLiteEmitOptions
{
    public const string SystemTextJsonPropertyName = "System.Text.Json.Serialization.JsonPropertyNameAttribute";
    public const string SystemTextJsonIgnore = "System.Text.Json.Serialization.JsonIgnoreAttribute";
    public const string SystemTextJsonEnumMemberName = "System.Text.Json.Serialization.JsonStringEnumMemberNameAttribute";
    public const string JsonLiteName = "Neemle.JsonLite.JsonLiteNameAttribute";
    public const string JsonLiteIgnore = "Neemle.JsonLite.JsonLiteIgnoreAttribute";
    public const string JsonLiteStringEnum = "Neemle.JsonLite.JsonLiteStringEnumAttribute";

    public static JsonLiteEmitOptions Default { get; } = new();

    public JsonLiteNaming Naming { get; init; } = JsonLiteNaming.CamelCase;

    public JsonLiteEnumStyle EnumStyle { get; init; } = JsonLiteEnumStyle.Number;

    public ImmutableArray<string> NameAttributes { get; init; } = ImmutableArray.Create(JsonLiteName, SystemTextJsonPropertyName);

    public ImmutableArray<string> IgnoreAttributes { get; init; } = ImmutableArray.Create(JsonLiteIgnore, SystemTextJsonIgnore);

    public ImmutableArray<string> StringEnumAttributes { get; init; } = ImmutableArray.Create(JsonLiteStringEnum);

    public ImmutableArray<string> EnumMemberNameAttributes { get; init; } = ImmutableArray.Create(JsonLiteName, SystemTextJsonEnumMemberName);

    public bool HonorJsonConverterAttribute { get; init; } = true;

    public ImmutableDictionary<string, JsonLiteAdapter> Adapters { get; init; } =
        ImmutableDictionary.Create<string, JsonLiteAdapter>(StringComparer.Ordinal);

    internal ImmutableArray<(string Property, string Value)> InvalidSettings { get; init; } =
        ImmutableArray<(string, string)>.Empty;

    public static JsonLiteEmitOptions FromBuildProperties(AnalyzerConfigOptions globalOptions)
    {
        var invalid = new List<(string, string)>();
        var options = Default;
        var naming = Read(globalOptions, "JsonLiteNaming");
        if (naming.Length > 0)
        {
            if (Enum.TryParse<JsonLiteNaming>(naming, true, out var n) && Enum.IsDefined(typeof(JsonLiteNaming), n)) options = options.With(naming: n);
            else invalid.Add(("JsonLiteNaming", naming));
        }
        var style = Read(globalOptions, "JsonLiteEnumStyle");
        if (style.Length > 0)
        {
            if (Enum.TryParse<JsonLiteEnumStyle>(style, true, out var s) && Enum.IsDefined(typeof(JsonLiteEnumStyle), s)) options = options.With(enumStyle: s);
            else invalid.Add(("JsonLiteEnumStyle", style));
        }
        return new JsonLiteEmitOptions
        {
            Naming = options.Naming,
            EnumStyle = options.EnumStyle,
            NameAttributes = options.NameAttributes.AddRange(List(globalOptions, "JsonLiteNameAttributes")),
            IgnoreAttributes = options.IgnoreAttributes.AddRange(List(globalOptions, "JsonLiteIgnoreAttributes")),
            StringEnumAttributes = options.StringEnumAttributes.AddRange(List(globalOptions, "JsonLiteStringEnumAttributes")),
            EnumMemberNameAttributes = options.EnumMemberNameAttributes,
            HonorJsonConverterAttribute = options.HonorJsonConverterAttribute,
            InvalidSettings = invalid.ToImmutableArray(),
        };
    }

    internal static string Read(AnalyzerConfigOptions options, string property) =>
        options.TryGetValue("build_property." + property, out var value) ? value.Trim() : "";

    internal static ImmutableArray<string> List(AnalyzerConfigOptions options, string property) =>
        Read(options, property)
            .Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(s => s.Trim())
            .Where(s => s.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToImmutableArray();

    private JsonLiteEmitOptions With(JsonLiteNaming? naming = null, JsonLiteEnumStyle? enumStyle = null) => new()
    {
        Naming = naming ?? Naming,
        EnumStyle = enumStyle ?? EnumStyle,
        NameAttributes = NameAttributes,
        IgnoreAttributes = IgnoreAttributes,
        StringEnumAttributes = StringEnumAttributes,
        EnumMemberNameAttributes = EnumMemberNameAttributes,
        HonorJsonConverterAttribute = HonorJsonConverterAttribute,
        Adapters = Adapters,
        InvalidSettings = InvalidSettings,
    };
}
