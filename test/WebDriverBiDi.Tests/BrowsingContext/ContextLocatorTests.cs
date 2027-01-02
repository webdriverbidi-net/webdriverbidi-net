namespace WebDriverBiDi.BrowsingContext;

using System.Text.Json;
using Newtonsoft.Json.Linq;

public class ContextLocatorTests
{
    [Fact]
    public void TestCanSerializeUsingBaseType()
    {
        Locator locator = new ContextLocator("myContext");
        Assert.NotEmpty(JsonSerializer.Serialize(locator));
    }

    [Fact]
    public void TestCanSerializeContextLocator()
    {
        ContextLocator value = new("myContext");
        Assert.Equal("myContext", value.BrowsingContextId);

        string json = JsonSerializer.Serialize(value);
        JObject parsed = JObject.Parse(json);

        Assert.Equal(2, parsed.Count);
        Assert.True(parsed.ContainsKey("type"));
        JToken? typeProperty = parsed["type"];
        Assert.NotNull(typeProperty);
        Assert.Equal(JTokenType.String, typeProperty.Type);
        Assert.Equal("context", typeProperty.Value<string>());

        Assert.True(parsed.ContainsKey("value"));
        JToken? valueProperty = parsed["value"];
        Assert.NotNull(valueProperty);

        JObject? contextValue = valueProperty as JObject;
        Assert.NotNull(contextValue);
        Assert.Single(contextValue);
        Assert.True(contextValue.ContainsKey("context"));

        JToken? context = contextValue["context"];
        Assert.NotNull(context);
        Assert.Equal(JTokenType.String, context.Type);
        Assert.Equal("myContext", context.Value<string>());
    }

    [Fact]
    public void TestCanSetBrowsingContextId()
    {
        ContextLocator properties = new("myContext") { BrowsingContextId = "myOtherContext" };
        Assert.Equal("myOtherContext", properties.BrowsingContextId);
        string json = JsonSerializer.Serialize(properties);
        JObject serialized = JObject.Parse(json);
        Assert.Equal(2, serialized.Count);

        Assert.True(serialized.ContainsKey("type"));
        JToken? type = serialized["type"];
        Assert.NotNull(type);
        Assert.Equal(JTokenType.String, type.Type);
        Assert.Equal("context", type.Value<string>());

        Assert.True(serialized.ContainsKey("value"));
        JObject? value = serialized["value"] as JObject;
        Assert.NotNull(value);
        Assert.Single(value);

        Assert.True(value.ContainsKey("context"));
        JToken? context = value["context"];
        Assert.NotNull(context);
        Assert.Equal(JTokenType.String, context.Type);
        Assert.Equal("myOtherContext", context.Value<string>());
    }
}
