using System.Text.Json;
using System.Text.Json.Serialization;
using Neemle.JsonLite;

namespace Neemle.JsonLite.Tests.Fixtures;

// A value of any shape as a member, a dictionary value and a list item. DynamicReference is the same shape over
// JsonElement, which is what System.Text.Json reads arbitrary JSON into.
[JsonLiteRoot]
[JsonLiteRoot(typeof(Dictionary<string, JsonLiteValue>))]
[JsonLiteRoot(typeof(List<JsonLiteValue>))]
public sealed class DynamicHolder
{
    public JsonLiteValue? Value { get; set; }
    public Dictionary<string, JsonLiteValue>? Fields { get; set; }
    public List<JsonLiteValue>? Terms { get; set; }
    public string? Name { get; set; }
}

public sealed class DynamicReference
{
    public JsonElement? Value { get; set; }
    public Dictionary<string, JsonElement>? Fields { get; set; }
    public List<JsonElement>? Terms { get; set; }
    public string? Name { get; set; }
}

[JsonConverter(typeof(JsonStringEnumConverter<Shade>))]
public enum Shade
{
    Light,
    [JsonStringEnumMemberName("dark-blue")]
    DarkBlue,
}

[JsonLiteStringEnum]
public enum LiteShade
{
    Light,
    [JsonLiteName("dark-blue")]
    DarkBlue,
}

// Every json.lite attribute, on the shape StjTagged gives with the System.Text.Json attribute each one mirrors. Both and
// Kept also carry a System.Text.Json attribute that the json.lite one overrides; StjTagged carries the outcome.
[JsonLiteRoot]
[JsonLiteDisallowUnmapped]
public sealed class LiteTagged
{
    [JsonLiteConstructor]
    public LiteTagged(int id, LiteShade shade)
    {
        Id = id;
        Shade = shade;
    }

    public LiteTagged(string unused) => Code = unused;

    [JsonLiteName("tag_id")]
    public int Id { get; }

    public LiteShade Shade { get; }

    [JsonLiteIgnore]
    public string? Secret { get; set; }

    [JsonLiteIgnore(JsonLiteIgnoreCondition.WhenWritingNull)]
    public string? Note { get; set; }

    [JsonLiteIgnore(Condition = JsonLiteIgnoreCondition.WhenWritingDefault)]
    public int Weight { get; set; }

    [JsonLiteRequired]
    public string Code { get; set; } = "";

    [JsonLiteStringEnum]
    public Color Hue { get; set; }

    [JsonLiteName("lite")]
    [JsonPropertyName("stj")]
    public int Both { get; set; }

    [JsonLiteIgnore(JsonLiteIgnoreCondition.Never)]
    [JsonIgnore]
    public int Kept { get; set; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class StjTagged
{
    [JsonConstructor]
    public StjTagged(int id, Shade shade)
    {
        Id = id;
        Shade = shade;
    }

    public StjTagged(string unused) => Code = unused;

    [JsonPropertyName("tag_id")]
    public int Id { get; }

    public Shade Shade { get; }

    [JsonIgnore]
    public string? Secret { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Note { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Weight { get; set; }

    [JsonRequired]
    public string Code { get; set; } = "";

    [JsonConverter(typeof(JsonStringEnumConverter<Color>))]
    public Color Hue { get; set; }

    [JsonPropertyName("lite")]
    public int Both { get; set; }

    public int Kept { get; set; }
}

// Names a root through an attribute of its own that json.lite knows only by the name in JsonLiteRootAttributes.
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter | AttributeTargets.Class)]
public sealed class StoredAsJsonAttribute : Attribute
{
}

public sealed class Preferences
{
    public string Theme { get; set; } = "";
    public List<Shortcut>? Shortcuts { get; set; }
}

public sealed record Shortcut(string Key, string Action);

public sealed class StoredEntity
{
    [StoredAsJson]
    public Preferences? Preferences { get; set; }

    [StoredAsJson]
    public Dictionary<string, JsonLiteValue>? Extra { get; set; }
}
