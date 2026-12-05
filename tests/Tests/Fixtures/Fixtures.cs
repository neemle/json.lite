using System.Text.Json;
using System.Text.Json.Serialization;
using Neemle.JsonLite;
using Neemle.JsonLite.Tests.Fixtures;

[assembly: JsonLiteRoot(typeof(Primitives))]
[assembly: JsonLiteRoot(typeof(Person))]
[assembly: JsonLiteRoot(typeof(WithRequired))]
[assembly: JsonLiteRoot(typeof(StrictPosition))]
[assembly: JsonLiteRoot(typeof(StrictSettable))]
[assembly: JsonLiteRoot(typeof(LooseSettable))]
[assembly: JsonLiteRoot(typeof(WriteOnly))]
[assembly: JsonLiteRoot(typeof(IgnoredSlot))]
[assembly: JsonLiteRoot(typeof(Derived))]
[assembly: JsonLiteRoot(typeof(OverrideReply))]
[assembly: JsonLiteRoot(typeof(OverrideCtorReply))]
[assembly: JsonLiteRoot(typeof(Outer<int>.Inner))]
[assembly: JsonLiteRoot(typeof(Outer<Box<string>>))]
[assembly: JsonLiteRoot(typeof(Collections))]
[assembly: JsonLiteRoot(typeof(Renamed))]
[assembly: JsonLiteRoot(typeof(WithElement))]
[assembly: JsonLiteRoot(typeof(Defaults))]
[assembly: JsonLiteRoot(typeof(CtorDefaults))]
[assembly: JsonLiteRoot(typeof(Holder))]
[assembly: JsonLiteRoot(typeof(Tree))]
[assembly: JsonLiteRoot(typeof(GetOnly))]
[assembly: JsonLiteRoot(typeof(List<Person>))]
[assembly: JsonLiteRoot(typeof(Dictionary<string, Box<Person>>))]
[assembly: JsonLiteRoot(typeof(int[]))]
[assembly: JsonLiteRoot(typeof(Guid))]
[assembly: JsonLiteRoot(typeof(Color))]
[assembly: JsonLiteRoot(typeof(Mood))]
[assembly: JsonLiteRoot(typeof(Point))]
[assembly: JsonLiteRoot(typeof(string))]
[assembly: JsonLiteRoot(typeof(Temporal))]
[assembly: JsonLiteRoot(typeof(DatedTerm))]
[assembly: JsonLiteRoot(typeof(List<Temporal>))]
[assembly: JsonLiteRoot(typeof(DateOnly))]
[assembly: JsonLiteRoot(typeof(TimeOnly?))]
[assembly: JsonLiteRoot(typeof(TimeSpan))]

namespace Neemle.JsonLite.Tests.Fixtures;

public enum Color
{
    Red,
    Green,
    Blue = 5,
}

[JsonConverter(typeof(JsonStringEnumConverter<Mood>))]
public enum Mood
{
    Happy,
    Sad,
    VeryHappy,
}

public enum Small : byte
{
    A = 1,
    B = 200,
}

public sealed class Primitives
{
    public string S { get; set; } = "";
    public string? NullableS { get; set; }
    public bool B { get; set; }
    public byte U8 { get; set; }
    public sbyte I8 { get; set; }
    public short I16 { get; set; }
    public ushort U16 { get; set; }
    public int I32 { get; set; }
    public uint U32 { get; set; }
    public long I64 { get; set; }
    public ulong U64 { get; set; }
    public float F32 { get; set; }
    public double F64 { get; set; }
    public decimal Money { get; set; }
    public char Letter { get; set; }
    public Guid Id { get; set; }
    public DateTime When { get; set; }
    public DateTimeOffset At { get; set; }
    public int? MaybeInt { get; set; }
    public Guid? MaybeId { get; set; }
    public Color Color { get; set; }
    public Color? MaybeColor { get; set; }
    public Mood Mood { get; set; }
    public Mood? MaybeMood { get; set; }
    public Small Small { get; set; }
    [JsonConverter(typeof(JsonStringEnumConverter<Color>))]
    public Color ColorAsText { get; set; }
}

public sealed record Person(string Name, int Age, IReadOnlyList<string> Tags)
{
    public string? Nick { get; init; }
}

public sealed class WithRequired
{
    public required string Id { get; init; }
    public required int Count { get; set; }
    public string? Note { get; set; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record StrictPosition([property: JsonRequired] Guid Id, [property: JsonRequired] double X, string? Note)
{
    public string Kind => "position";
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class StrictSettable
{
    [JsonRequired]
    public int Count { get; set; }

    [JsonRequired]
    public string Code { get; init; } = "";

    public string? Name { get; set; }
}

public sealed record WriteOnly(string Name, [property: JsonIgnore] List<int> Hidden)
{
    public int Count => Hidden?.Count ?? -1;
}

public sealed record IgnoredSlot(string Name, [property: JsonIgnore] List<int> Items, string Last)
{
    public string Middle => "m";

    [JsonPropertyName("items")]
    public int ItemCount => Items?.Count ?? 0;
}

public sealed class LooseSettable
{
    [JsonRequired]
    public bool Flag { get; set; }

    public int Other { get; set; }
}

public class Base
{
    public int BaseValue { get; set; }
    public string? Shared { get; set; }
}

public sealed class Derived : Base
{
    public int DerivedValue { get; set; }
}

public class OverrideBase
{
    public virtual string Secret { get; set; } = "";
}

// The ignore attribute sits on the override; the virtual base member carries none.
public sealed class OverrideReply : OverrideBase
{
    public int Count { get; set; } = 1;

    [JsonIgnore]
    public override string Secret { get; set; } = "private-token";
}

public sealed class OverrideCtorReply : OverrideBase
{
    public OverrideCtorReply(int count, string secret = "fallback")
    {
        Count = count;
        Secret = secret + "!";
    }

    public int Count { get; }

    [JsonIgnore]
    public override string Secret { get; set; }
}

public sealed class Outer<T>
{
    public T? Value { get; set; }

    public sealed class Inner
    {
        public T? Item { get; set; }
        public List<T>? Items { get; set; }
    }
}

public sealed class Box<T>
{
    public T? Content { get; set; }
}

public sealed class Collections
{
    public List<int>? Numbers { get; set; }
    public int[]? Array { get; set; }
    public IReadOnlyList<Person>? People { get; set; }
    public IEnumerable<string>? Words { get; set; }
    public Dictionary<string, int>? Counts { get; set; }
    public IReadOnlyDictionary<string, Box<Person>>? Boxes { get; set; }
    public Dictionary<string, Guid[]>? Links { get; set; }
    public Dictionary<string, Box<List<string>>>? Nested { get; set; }
    public List<Dictionary<string, Box<int>>>? Deep { get; set; }
    public IList<string?>? Holes { get; set; }
}

public sealed class Renamed
{
    [JsonPropertyName("x_id")]
    public int Id { get; set; }

    [JsonIgnore]
    public string? Secret { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Optional { get; set; }

    public string URLValue { get; set; } = "";
    public string IOStream { get; set; } = "";
    public string ID { get; set; } = "";
    public string Ünïcode { get; set; } = "";
}

public sealed class WithElement
{
    public JsonElement Payload { get; set; }
    public JsonElement? Maybe { get; set; }
    public string? Name { get; set; }
}

public sealed class Defaults
{
    public List<string> Items { get; set; } = new() { "seed" };
    public string Label { get; set; } = "default";
    public string InitLabel { get; init; } = "init-default";
}

public sealed record CtorDefaults(string Name, int Size = 7, Color Color = Color.Green, string? Note = null);

public readonly record struct Point(int X, int Y);

public sealed class Holder
{
    public Point P { get; set; }
    public Point? MaybeP { get; set; }
    public List<Point>? Points { get; set; }
}

public sealed class Tree
{
    public string Name { get; set; } = "";
    public List<Tree>? Children { get; set; }
}

public sealed class GetOnly
{
    public int Computed => 42;
    public string Name { get; set; } = "";
}

[JsonLiteRoot]
[JsonLiteRoot(typeof(List<DefaultSkips>))]
public sealed class DefaultSkips
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Count { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int? MaybeCount { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public string? Text { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public Point At { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public Color Color { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public List<string>? Tags { get; init; }

    public string Always { get; set; } = "";
}

public sealed class Temporal
{
    public DateOnly Day { get; set; }
    public DateOnly? MaybeDay { get; set; }
    public TimeOnly Time { get; set; }
    public TimeOnly? MaybeTime { get; set; }
    public TimeSpan Span { get; set; }
    public TimeSpan? MaybeSpan { get; set; }
    public List<DateOnly>? Days { get; set; }
    public Dictionary<string, TimeOnly>? Opens { get; set; }
}

public sealed record DatedTerm(DateOnly EffectiveFrom, DateOnly? EffectiveTo, TimeOnly OpensAt, TimeSpan Grace);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(Primitives))]
[JsonSerializable(typeof(Person))]
[JsonSerializable(typeof(WithRequired))]
[JsonSerializable(typeof(StrictPosition))]
[JsonSerializable(typeof(StrictSettable))]
[JsonSerializable(typeof(LooseSettable))]
[JsonSerializable(typeof(WriteOnly))]
[JsonSerializable(typeof(IgnoredSlot))]
[JsonSerializable(typeof(Derived))]
[JsonSerializable(typeof(OverrideReply))]
[JsonSerializable(typeof(OverrideCtorReply))]
[JsonSerializable(typeof(Outer<int>.Inner))]
[JsonSerializable(typeof(Outer<Box<string>>))]
[JsonSerializable(typeof(Collections))]
[JsonSerializable(typeof(Renamed))]
[JsonSerializable(typeof(WithElement))]
[JsonSerializable(typeof(Defaults))]
[JsonSerializable(typeof(CtorDefaults))]
[JsonSerializable(typeof(Holder))]
[JsonSerializable(typeof(Tree))]
[JsonSerializable(typeof(GetOnly))]
[JsonSerializable(typeof(DefaultSkips))]
[JsonSerializable(typeof(List<DefaultSkips>))]
[JsonSerializable(typeof(List<Person>))]
[JsonSerializable(typeof(Dictionary<string, Box<Person>>))]
[JsonSerializable(typeof(int[]))]
[JsonSerializable(typeof(Guid))]
[JsonSerializable(typeof(Color))]
[JsonSerializable(typeof(Mood))]
[JsonSerializable(typeof(Point))]
[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(Temporal))]
[JsonSerializable(typeof(DatedTerm))]
[JsonSerializable(typeof(List<Temporal>))]
[JsonSerializable(typeof(DateOnly))]
[JsonSerializable(typeof(TimeOnly?))]
[JsonSerializable(typeof(TimeSpan))]
[JsonSerializable(typeof(JsonElement))]
[JsonSerializable(typeof(DynamicReference))]
[JsonSerializable(typeof(Dictionary<string, JsonElement>))]
[JsonSerializable(typeof(List<JsonElement>))]
[JsonSerializable(typeof(StjTagged))]
[JsonSerializable(typeof(Preferences))]
public sealed partial class ReferenceContext : JsonSerializerContext
{
}
