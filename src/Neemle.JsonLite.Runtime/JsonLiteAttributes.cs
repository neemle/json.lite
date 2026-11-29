using System;

namespace Neemle.JsonLite;

// The JSON name of a property, or of an enum member written as a string. Used as written: JsonLiteNaming does not
// apply to it. Where System.Text.Json's [JsonPropertyName] or [JsonStringEnumMemberName] is also present, this one wins.
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field, AllowMultiple = false)]
public sealed class JsonLiteNameAttribute : Attribute
{
    public JsonLiteNameAttribute(string name) => Name = name;

    public string Name { get; }
}

// When a property is left out of its JSON object. The values and names are those of System.Text.Json's
// JsonIgnoreCondition that json.lite implements.
public enum JsonLiteIgnoreCondition
{
    Never = 0,
    Always = 1,
    WhenWritingDefault = 2,
    WhenWritingNull = 3,
}

// Without a condition the property is neither written nor read. WhenWritingNull and WhenWritingDefault leave it out of
// the output when it is null or default(T), and still read it. Where System.Text.Json's [JsonIgnore] is also present,
// this one wins.
[AttributeUsage(AttributeTargets.Property, AllowMultiple = false)]
public sealed class JsonLiteIgnoreAttribute : Attribute
{
    public JsonLiteIgnoreAttribute()
    {
    }

    public JsonLiteIgnoreAttribute(JsonLiteIgnoreCondition condition) => Condition = condition;

    public JsonLiteIgnoreCondition Condition { get; set; } = JsonLiteIgnoreCondition.Always;
}

// On an enum, or on a property of an enum type: that enum is written and read as its member names, whatever
// JsonLiteEnumStyle says.
[AttributeUsage(AttributeTargets.Enum | AttributeTargets.Property, AllowMultiple = false)]
public sealed class JsonLiteStringEnumAttribute : Attribute
{
}

// A property that must be present when its object is read; a missing one is refused, as for a C# required member.
[AttributeUsage(AttributeTargets.Property, AllowMultiple = false)]
public sealed class JsonLiteRequiredAttribute : Attribute
{
}

// The constructor json.lite reads an object through, when the type has several.
[AttributeUsage(AttributeTargets.Constructor, AllowMultiple = false)]
public sealed class JsonLiteConstructorAttribute : Attribute
{
}

// On a class or struct: a member of its JSON object that it does not map is refused instead of skipped.
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, AllowMultiple = false)]
public sealed class JsonLiteDisallowUnmappedAttribute : Attribute
{
}
