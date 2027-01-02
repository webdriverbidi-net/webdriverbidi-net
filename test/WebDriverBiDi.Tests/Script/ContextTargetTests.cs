namespace WebDriverBiDi.Script;

using System.Text.Json;
using Newtonsoft.Json.Linq;

public class ContextTargetTests
{
    [Fact]
    public void TestCanSerialize()
    {
        Target target = new ContextTarget("myContext")
        {
            Sandbox = "mySandbox"
        };
        string json = JsonSerializer.Serialize(target);
        JObject deserialized = JObject.Parse(json);
        Assert.Equal(2, deserialized.Count);
        Assert.True(deserialized.ContainsKey("context"));
        JToken? contextValue = deserialized.GetValue("context");
        Assert.NotNull(contextValue);
        JToken? sandboxValue = deserialized.GetValue("sandbox");
        Assert.NotNull(sandboxValue);

        Assert.Equal(JTokenType.String, contextValue.Type);
        Assert.Equal("myContext", (string?)contextValue);
        Assert.Equal(JTokenType.String, sandboxValue.Type);
        Assert.Equal("mySandbox", (string?)sandboxValue);
    }

    [Fact]
    public void TestCanChangeBrowsingContextId()
    {
        Target target = new ContextTarget("first") { BrowsingContextId = "second" };
        string json = JsonSerializer.Serialize(target);
        JObject serialized = JObject.Parse(json);
        Assert.Single(serialized);

        Assert.True(serialized.ContainsKey("context"));
        JToken? context = serialized["context"];
        Assert.NotNull(context);
        Assert.Equal(JTokenType.String, context.Type);
        Assert.Equal("second", context.Value<string>());
    }
}
