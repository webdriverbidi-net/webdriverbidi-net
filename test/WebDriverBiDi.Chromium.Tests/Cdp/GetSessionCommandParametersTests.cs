namespace WebDriverBiDi.Chromium.Cdp;

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Newtonsoft.Json.Linq;

public class GetSessionCommandParametersTests
{
    private readonly JsonSerializerOptions options = new()
    {
        RespectNullableAnnotations = true,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
    };

    [Fact]
    public void TestCommandName()
    {
        GetSessionCommandParameters properties = new("myContext");
        Assert.Equal("goog:cdp.getSession", properties.MethodName);
    }

    [Fact]
    public void TestCanSerializeParameters()
    {
        GetSessionCommandParameters properties = new("myContext");
        string json = JsonSerializer.Serialize(properties, this.options);
        JObject serialized = JObject.Parse(json);
        Assert.Single(serialized);

        Assert.True(serialized.ContainsKey("context"));
        JToken? context = serialized["context"];
        Assert.NotNull(context);
        Assert.Equal(JTokenType.String, context.Type);
        Assert.Equal("myContext", context.Value<string>());
    }
}
