namespace WebDriverBiDi.Firefox.Profiler;

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Newtonsoft.Json.Linq;

public class StartPresetCommandParametersTests
{
    private readonly JsonSerializerOptions options = new()
    {
        RespectNullableAnnotations = true,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
    };

    [Fact]
    public void TestCommandName()
    {
        StartPresetCommandParameters properties = new("web-developer");
        Assert.Equal("moz:profiler.start", properties.MethodName);
    }

    [Fact]
    public void TestCanSerializeParameters()
    {
        StartPresetCommandParameters properties = new("web-developer");
        string json = JsonSerializer.Serialize(properties, this.options);
        JObject serialized = JObject.Parse(json);
        Assert.Single(serialized);

        Assert.True(serialized.ContainsKey("preset"));
        JToken? preset = serialized["preset"];
        Assert.NotNull(preset);
        Assert.Equal(JTokenType.String, preset.Type);
        Assert.Equal("web-developer", preset.Value<string>());
    }

    [Fact]
    public void TestCanSerializeParametersWithActiveBrowsingContext()
    {
        StartPresetCommandParameters properties = new("web-developer") { ActiveBrowsingContextId = "myContext" };
        string json = JsonSerializer.Serialize(properties, this.options);
        JObject serialized = JObject.Parse(json);
        Assert.Equal(2, serialized.Count);

        Assert.True(serialized.ContainsKey("preset"));
        JToken? preset = serialized["preset"];
        Assert.NotNull(preset);
        Assert.Equal(JTokenType.String, preset.Type);
        Assert.Equal("web-developer", preset.Value<string>());

        Assert.True(serialized.ContainsKey("activeContext"));
        JToken? activeContext = serialized["activeContext"];
        Assert.NotNull(activeContext);
        Assert.Equal(JTokenType.String, activeContext.Type);
        Assert.Equal("myContext", activeContext.Value<string>());
    }
}
