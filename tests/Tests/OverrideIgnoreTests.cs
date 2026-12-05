using System.Text.Json;
using Neemle.JsonLite.Tests.Fixtures;
using Xunit;

namespace Neemle.JsonLite.Tests;

// JSON-2: an ignore attribute on an override of a virtual property takes the member out of the wire, as it takes it out of
// a schema built from the same attributes. The codec used to read only the attributes of the virtual base member.
public sealed class OverrideIgnoreTests
{
    private static readonly JsonSerializerOptions Stj = new()
    {
        TypeInfoResolver = ReferenceContext.Default,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    [Fact]
    public void An_ignored_override_writes_no_value_and_the_bytes_match_System_Text_Json()
    {
        var text = JsonCodec<OverrideReply>.Serialize(new OverrideReply());
        Assert.Equal("{\"count\":1}", text);
        Assert.DoesNotContain("private-token", text, StringComparison.Ordinal);
        Assert.Equal(JsonSerializer.Serialize(new OverrideReply(), Stj), text);
    }

    [Fact]
    public void An_ignored_override_is_not_read_either_like_System_Text_Json()
    {
        const string input = "{\"count\":5,\"secret\":\"attacker\"}";
        var lite = JsonCodec<OverrideReply>.Deserialize(input);
        var stj = JsonSerializer.Deserialize<OverrideReply>(input, Stj)!;
        Assert.Equal(5, lite.Count);
        Assert.Equal("private-token", lite.Secret);
        Assert.Equal(stj.Secret, lite.Secret);
    }

    [Fact]
    public void A_constructor_parameter_bound_to_an_ignored_override_receives_its_default_like_System_Text_Json()
    {
        const string input = "{\"count\":2,\"secret\":\"attacker\"}";
        var lite = JsonCodec<OverrideCtorReply>.Deserialize(input);
        var stj = JsonSerializer.Deserialize<OverrideCtorReply>(input, Stj)!;
        Assert.Equal("fallback!", lite.Secret);
        Assert.Equal(stj.Secret, lite.Secret);
        Assert.Equal("{\"count\":2}", JsonCodec<OverrideCtorReply>.Serialize(lite));
    }
}
