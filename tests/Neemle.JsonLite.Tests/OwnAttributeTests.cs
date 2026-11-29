using System.Text.Json;
using Neemle.JsonLite.Tests.Fixtures;
using Xunit;

namespace Neemle.JsonLite.Tests;

public sealed class OwnAttributeTests
{
    private static StjTagged Reference() => new(7, Shade.DarkBlue)
    {
        Secret = "s", Note = "n", Weight = 3, Code = "c", Hue = Color.Blue, Both = 4, Kept = 5,
    };

    private static LiteTagged Lite() => new(7, LiteShade.DarkBlue)
    {
        Secret = "s", Note = "n", Weight = 3, Code = "c", Hue = Color.Blue, Both = 4, Kept = 5,
    };

    [Fact]
    public void Json_lite_attributes_write_the_bytes_of_the_System_Text_Json_attributes_they_mirror()
    {
        Assert.Equal(JsonSerializer.Serialize(Reference(), Mirror.StjDefault), JsonCodec<LiteTagged>.Serialize(Lite()));
        var bare = new LiteTagged(0, LiteShade.Light);
        Assert.Equal(JsonSerializer.Serialize(new StjTagged(0, Shade.Light), Mirror.StjDefault), JsonCodec<LiteTagged>.Serialize(bare));
        Assert.Equal("{\"tag_id\":7,\"shade\":\"dark-blue\",\"note\":\"n\",\"weight\":3,\"code\":\"c\",\"hue\":\"Blue\",\"lite\":4,\"kept\":5}",
            JsonCodec<LiteTagged>.Serialize(Lite()));
    }

    [Fact]
    public void Json_lite_attributes_accept_and_refuse_what_the_System_Text_Json_attributes_they_mirror_do()
    {
        var failures = new List<string>();
        var before = Mirror.Compared;
        foreach (var input in DifferentialTests.Mutations(JsonSerializer.Serialize(Reference(), Mirror.StjDefault)).Distinct(StringComparer.Ordinal))
            Mirror.Compare<LiteTagged, StjTagged>(Mirror.Utf8(input), input, failures);
        Assert.True(Mirror.Compared - before > 1000, $"only {Mirror.Compared - before} comparisons ran");
        Mirror.AssertNone(failures);
    }

    [Fact]
    public void On_one_member_the_json_lite_attribute_wins_over_the_System_Text_Json_one()
    {
        var text = JsonCodec<LiteTagged>.Serialize(Lite());
        Assert.Contains("\"lite\":4", text);
        Assert.DoesNotContain("\"stj\"", text);
        Assert.Contains("\"kept\":5", text);
        var read = JsonCodec<LiteTagged>.Deserialize("{\"tag_id\":1,\"shade\":\"DARK-BLUE\",\"code\":\"x\",\"lite\":2,\"kept\":3}");
        Assert.Equal((1, LiteShade.DarkBlue, 2, 3), (read.Id, read.Shade, read.Both, read.Kept));
        Assert.ThrowsAny<JsonException>(() => JsonCodec<LiteTagged>.Deserialize("{\"code\":\"x\",\"stj\":2}"));
    }

    [Fact]
    public void A_type_named_by_a_root_attribute_json_lite_knows_only_by_name_gets_a_codec_and_so_do_the_types_it_reaches()
    {
        Assert.True(JsonCodec<Preferences>.IsRegistered);
        Assert.True(JsonCodec<Shortcut>.IsRegistered);
        Assert.True(JsonCodec<Dictionary<string, JsonLiteValue>>.IsRegistered);
        Assert.False(JsonCodec<StoredEntity>.IsRegistered);
        var preferences = new Preferences { Theme = "dark", Shortcuts = new() { new Shortcut("k", "open") } };
        var text = JsonCodec<Preferences>.Serialize(preferences);
        Assert.Equal(JsonSerializer.Serialize(preferences, Mirror.StjDefault), text);
        Assert.Equal("open", JsonCodec<Preferences>.Deserialize(text).Shortcuts![0].Action);
    }
}
