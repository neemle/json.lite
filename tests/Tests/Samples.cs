using System.Text.Json;
using Neemle.JsonLite.Tests.Fixtures;

namespace Neemle.JsonLite.Tests;

internal static class Samples
{
    internal static Primitives Primitives(Random? random = null)
    {
        if (random is null)
            return new Primitives
            {
                S = "plain \"quoted\" <tag> & é ✓ \u0001",
                NullableS = null,
                B = true,
                U8 = 255,
                I8 = -128,
                I16 = -32768,
                U16 = 65535,
                I32 = int.MinValue,
                U32 = uint.MaxValue,
                I64 = long.MinValue,
                U64 = ulong.MaxValue,
                F32 = 3.4028235E+38f,
                F64 = 0.1,
                Money = 79228162514264337593543950335m,
                Letter = 'ж',
                Id = Guid.Parse("6f9619ff-8b86-d011-b42d-00cf4fc964ff"),
                When = new DateTime(2026, 11, 28, 10, 20, 30, 123, DateTimeKind.Utc),
                At = new DateTimeOffset(2026, 11, 28, 10, 20, 30, TimeSpan.FromHours(2)),
                MaybeInt = 0,
                MaybeId = null,
                Color = Color.Blue,
                MaybeColor = (Color)42,
                Mood = Mood.VeryHappy,
                MaybeMood = null,
                Small = Small.B,
                ColorAsText = Color.Green,
            };
        return new Primitives
        {
            S = RandomString(random),
            NullableS = random.Next(3) == 0 ? null : RandomString(random),
            B = random.Next(2) == 0,
            U8 = (byte)random.Next(256),
            I8 = (sbyte)random.Next(-128, 128),
            I16 = (short)random.Next(short.MinValue, short.MaxValue + 1),
            U16 = (ushort)random.Next(ushort.MaxValue + 1),
            I32 = random.Next(int.MinValue, int.MaxValue),
            U32 = (uint)random.NextInt64(0, uint.MaxValue),
            I64 = random.NextInt64(long.MinValue, long.MaxValue),
            U64 = (ulong)random.NextInt64() * 2,
            F32 = (float)(random.NextDouble() * 1e6 - 5e5),
            F64 = random.NextDouble() * Math.Pow(10, random.Next(-20, 20)),
            Money = new decimal(random.Next(), random.Next(), random.Next(), random.Next(2) == 0, (byte)random.Next(29)),
            Letter = (char)random.Next(32, 0xD7FF),
            Id = new Guid(Bytes(random, 16)),
            When = new DateTime(random.NextInt64(DateTime.MinValue.Ticks, DateTime.MaxValue.Ticks), (DateTimeKind)random.Next(3)),
            At = new DateTimeOffset(random.NextInt64(DateTime.MinValue.Ticks + TimeSpan.TicksPerDay, DateTime.MaxValue.Ticks - TimeSpan.TicksPerDay),
                TimeSpan.FromMinutes(random.Next(-14 * 60, 14 * 60))),
            MaybeInt = random.Next(2) == 0 ? null : random.Next(),
            MaybeId = random.Next(2) == 0 ? null : new Guid(Bytes(random, 16)),
            Color = (Color)random.Next(-1, 7),
            MaybeColor = random.Next(2) == 0 ? null : (Color)random.Next(0, 6),
            Mood = (Mood)random.Next(0, 4),
            MaybeMood = random.Next(2) == 0 ? null : (Mood)random.Next(0, 3),
            Small = (Small)random.Next(0, 256),
            ColorAsText = (Color)random.Next(0, 6),
        };
    }

    private static string RandomString(Random random)
    {
        var length = random.Next(0, 24);
        var chars = new char[length];
        for (var i = 0; i < length; i++)
        {
            var c = (char)random.Next(0, 0x2FFF);
            chars[i] = char.IsSurrogate(c) ? 'x' : c;
        }
        return new string(chars);
    }

    private static byte[] Bytes(Random random, int count)
    {
        var bytes = new byte[count];
        random.NextBytes(bytes);
        return bytes;
    }

    internal static Person Person() => new("Ada", 36, new[] { "math", "engines" }) { Nick = "countess" };

    internal static WithRequired WithRequired() => new() { Id = "r-1", Count = 3, Note = null };

    internal static StrictPosition StrictPosition() => new(new Guid("00000000-0000-0000-0000-000000000007"), 2.5, "n");

    internal static StrictSettable StrictSettable() => new() { Count = 4, Code = "c", Name = null };

    internal static LooseSettable LooseSettable() => new() { Flag = true, Other = 9 };

    internal static WriteOnly WriteOnly() => new("w", new List<int> { 1, 2 });

    internal static IgnoredSlot IgnoredSlot() => new("n", new List<int> { 1, 2, 3 }, "z");

    internal static Derived Derived() => new() { BaseValue = 1, Shared = "s", DerivedValue = 2 };

    internal static OverrideReply OverrideReply() => new();

    internal static Outer<int>.Inner Inner() => new() { Item = 7, Items = new List<int> { 1, 2, 3 } };

    internal static Outer<Box<string>> OuterBox() => new() { Value = new Box<string> { Content = "inside" } };

    internal static Collections Collections() => new()
    {
        Numbers = new List<int> { 1, -2, 3 },
        Array = new[] { 4, 5 },
        People = new[] { Person(), new Person("Bob", 1, Array.Empty<string>()) },
        Words = new[] { "a", "b" },
        Counts = new Dictionary<string, int> { ["zeta"] = 1, ["alpha"] = 2, ["Mixed Case"] = 3 },
        Boxes = new Dictionary<string, Box<Person>> { ["p"] = new() { Content = Person() }, ["empty"] = new() },
        Links = new Dictionary<string, Guid[]> { ["k"] = new[] { Guid.Empty, Guid.Parse("00000000-0000-0000-0000-000000000001") } },
        Nested = new Dictionary<string, Box<List<string>>> { ["n"] = new() { Content = new List<string> { "x" } } },
        Deep = new List<Dictionary<string, Box<int>>> { new() { ["d"] = new() { Content = 9 } } },
        Holes = new List<string?> { "a", null, "c" },
    };

    internal static Renamed Renamed() => new()
    {
        Id = 5, Secret = "hidden", Optional = null, URLValue = "u", IOStream = "io", ID = "id", Ünïcode = "ü",
    };

    internal static WithElement WithElement() => new()
    {
        Payload = JsonDocument.Parse("""{"any":[1,"two",{"three":null}],"n":1.50}""").RootElement.Clone(),
        Maybe = null,
        Name = "e",
    };

    internal static Defaults Defaults() => new() { Items = new List<string> { "a" }, Label = "l", InitLabel = "i" };

    internal static CtorDefaults CtorDefaults() => new("c", 3, Color.Red, "note");

    internal static Holder Holder() => new() { P = new Point(1, 2), MaybeP = null, Points = new List<Point> { new(3, 4) } };

    internal static Tree Tree() => new()
    {
        Name = "root",
        Children = new List<Tree> { new() { Name = "leaf" }, new() { Name = "branch", Children = new List<Tree> { new() { Name = "deep" } } } },
    };

    internal static GetOnly GetOnly() => new() { Name = "g" };

    internal static Temporal Temporal(Random? random = null)
    {
        if (random is null)
            return new Temporal
            {
                Day = new DateOnly(2026, 12, 1),
                MaybeDay = null,
                Time = new TimeOnly(9, 5, 7, 123, 456),
                MaybeTime = TimeOnly.MinValue,
                Span = new TimeSpan(1, 2, 3, 4, 5),
                MaybeSpan = TimeSpan.FromTicks(-1),
                Days = new List<DateOnly> { DateOnly.MinValue, DateOnly.MaxValue, new(2024, 2, 29) },
                Opens = new Dictionary<string, TimeOnly> { ["mon"] = new(8, 0), ["end"] = TimeOnly.MaxValue },
            };
        return new Temporal
        {
            Day = DateOnly.FromDayNumber(random.Next(DateOnly.MaxValue.DayNumber + 1)),
            MaybeDay = random.Next(2) == 0 ? null : DateOnly.FromDayNumber(random.Next(DateOnly.MaxValue.DayNumber + 1)),
            Time = new TimeOnly(random.Next(3) == 0 ? random.Next(24) * TimeSpan.TicksPerHour : random.NextInt64(TimeOnly.MaxValue.Ticks + 1)),
            MaybeTime = random.Next(2) == 0 ? null : new TimeOnly(random.NextInt64(TimeOnly.MaxValue.Ticks + 1)),
            Span = new TimeSpan(random.Next(3) == 0 ? random.Next(-100, 100) * TimeSpan.TicksPerSecond : random.NextInt64(long.MinValue, long.MaxValue)),
            MaybeSpan = random.Next(2) == 0 ? null : new TimeSpan(random.NextInt64(-TimeSpan.TicksPerDay * 3, TimeSpan.TicksPerDay * 3)),
        };
    }

    internal static DatedTerm DatedTerm() => new(new DateOnly(2026, 12, 1), null, new TimeOnly(9, 30), TimeSpan.FromMinutes(90));

    internal static DefaultSkips DefaultSkipsSet() => new()
    {
        Count = -3, MaybeCount = 0, Text = "", At = new Point(0, 1), Color = Color.Blue, Tags = new List<string>(), Always = "a",
    };

    internal static DynamicReference DynamicReference() => new()
    {
        Value = Element("{\"a\":[1,2.50,\"x\",true,null,{\"b\":-0}],\"c\":1e2}"),
        Fields = new Dictionary<string, JsonElement>
        {
            ["price"] = Element("1.50"),
            ["label"] = Element("\"t\""),
            ["place"] = Element("{\"lat\":50.45,\"tags\":[]}"),
        },
        Terms = new List<JsonElement> { Element("\"x\""), Element("1"), Element("{\"op\":\"eq\",\"value\":null}") },
        Name = "n",
    };

    private static JsonElement Element(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }
}
