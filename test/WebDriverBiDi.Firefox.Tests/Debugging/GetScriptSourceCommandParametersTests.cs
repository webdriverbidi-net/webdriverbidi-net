namespace WebDriverBiDi.Firefox.Debugging;

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Newtonsoft.Json.Linq;

public class GetScriptSourceCommandParametersTests
{
    private readonly JsonSerializerOptions options = new()
    {
        RespectNullableAnnotations = true,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
    };

    [Fact]
    public void TestCommandName()
    {
        GetScriptSourceCommandParameters properties = new("myContext", "https://example.com/script.js");
        Assert.Equal("moz:debugging.getScriptSource", properties.MethodName);
    }

    [Fact]
    public void TestCanSerializeParameters()
    {
        GetScriptSourceCommandParameters properties = new("myContext", "https://example.com/script.js");
        string json = JsonSerializer.Serialize(properties, this.options);
        JObject serialized = JObject.Parse(json);
        Assert.Equal(2, serialized.Count);

        Assert.True(serialized.ContainsKey("context"));
        JToken? context = serialized["context"];
        Assert.NotNull(context);
        Assert.Equal(JTokenType.String, context.Type);
        Assert.Equal("myContext", context.Value<string>());

        Assert.True(serialized.ContainsKey("scriptUrl"));
        JToken? scriptUrl = serialized["scriptUrl"];
        Assert.NotNull(scriptUrl);
        Assert.Equal(JTokenType.String, scriptUrl.Type);
        Assert.Equal("https://example.com/script.js", scriptUrl.Value<string>());
    }
}
