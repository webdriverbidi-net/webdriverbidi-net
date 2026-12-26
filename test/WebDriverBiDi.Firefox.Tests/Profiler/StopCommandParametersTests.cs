namespace WebDriverBiDi.Firefox.Profiler;

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Newtonsoft.Json.Linq;

public class StopCommandParametersTests
{
    private readonly JsonSerializerOptions options = new()
    {
        RespectNullableAnnotations = true,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
    };

    [Fact]
    public void TestCommandName()
    {
        StopCommandParameters properties = new();
        Assert.Equal("moz:profiler.stop", properties.MethodName);
    }

    [Fact]
    public void TestCanSerializeParameters()
    {
        StopCommandParameters properties = new();
        string json = JsonSerializer.Serialize(properties, this.options);
        JObject serialized = JObject.Parse(json);
        Assert.Empty(serialized);
    }

    [Fact]
    public void TestCanSerializeParametersWithDiscardTrue()
    {
        StopCommandParameters properties = new() { DiscardRecording = true };
        string json = JsonSerializer.Serialize(properties, this.options);
        JObject serialized = JObject.Parse(json);
        Assert.Single(serialized);

        Assert.True(serialized.ContainsKey("discard"));
        JToken? discard = serialized["discard"];
        Assert.NotNull(discard);
        Assert.Equal(JTokenType.Boolean, discard.Type);
        Assert.True(discard.Value<bool>());
    }

    [Fact]
    public void TestCanSerializeParametersWithDiscardFalse()
    {
        StopCommandParameters properties = new() { DiscardRecording = false };
        string json = JsonSerializer.Serialize(properties, this.options);
        JObject serialized = JObject.Parse(json);
        Assert.Single(serialized);

        Assert.True(serialized.ContainsKey("discard"));
        JToken? discard = serialized["discard"];
        Assert.NotNull(discard);
        Assert.Equal(JTokenType.Boolean, discard.Type);
        Assert.False(discard.Value<bool>());
    }
}
