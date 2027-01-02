namespace WebDriverBiDi.Input;

using System.Text.Json;
using Newtonsoft.Json.Linq;
using WebDriverBiDi.Script;

public class NoneSourceActionsTests
{
    [Fact]
    public void TestCanSerializeParameters()
    {
        NoneSourceActions properties = new();
        string json = JsonSerializer.Serialize(properties);
        JObject serialized = JObject.Parse(json);
        Assert.Equal(3, serialized.Count);

        Assert.True(serialized.ContainsKey("id"));
        JToken? id = serialized["id"];
        Assert.NotNull(id);
        Assert.Equal(JTokenType.String, id.Type);

        Assert.True(serialized.ContainsKey("type"));
        JToken? type = serialized["type"];
        Assert.NotNull(type);
        Assert.Equal(JTokenType.String, type.Type);
        Assert.Equal("none", type.Value<string>());

        Assert.True(serialized.ContainsKey("actions"));
        JToken? actionsToken = serialized["actions"];
        Assert.NotNull(actionsToken);
        Assert.Equal(JTokenType.Array, actionsToken.Type);
        JArray? actionsArray = actionsToken.Value<JArray>();
        Assert.NotNull(actionsArray);
        Assert.Empty(actionsArray);
    }

    [Fact]
    public void TestCanSerializeParametersWithActions()
    {
        SharedReference sharedRef = new("mySharedReferenceId");
        NoneSourceActions properties = new();
        properties.Actions.Add(new PauseAction());
        properties.Actions.Add(new ScrollIntoViewAction(new ElementOrigin(sharedRef)));
        string json = JsonSerializer.Serialize(properties);
        JObject serialized = JObject.Parse(json);
        Assert.Equal(3, serialized.Count);

        Assert.True(serialized.ContainsKey("id"));
        JToken? id = serialized["id"];
        Assert.NotNull(id);
        Assert.Equal(JTokenType.String, id.Type);

        Assert.True(serialized.ContainsKey("type"));
        JToken? type = serialized["type"];
        Assert.NotNull(type);
        Assert.Equal(JTokenType.String, type.Type);
        Assert.Equal("none", type.Value<string>());

        Assert.True(serialized.ContainsKey("actions"));
        JToken? actionsToken = serialized["actions"];
        Assert.NotNull(actionsToken);
        Assert.Equal(JTokenType.Array, actionsToken.Type);
        JArray? actionsArray = actionsToken.Value<JArray>();
        Assert.NotNull(actionsArray);
        Assert.Equal(2, actionsArray.Count);

        JToken? pauseActionToken = actionsArray[0];
        Assert.NotNull(pauseActionToken);
        Assert.Equal(JTokenType.Object, pauseActionToken.Type);

        JObject? pauseAction = pauseActionToken.Value<JObject>();
        Assert.NotNull(pauseAction);
        Assert.Single(pauseAction);

        Assert.True(pauseAction.ContainsKey("type"));
        JToken? pauseActionType = pauseAction["type"];
        Assert.NotNull(pauseActionType);
        Assert.Equal(JTokenType.String, pauseActionType.Type);
        Assert.Equal("pause", pauseActionType.Value<string>());

        JToken? scrollActionToken = actionsArray[1];
        Assert.NotNull(scrollActionToken);
        Assert.Equal(JTokenType.Object, scrollActionToken.Type);

        JObject? scrollAction = scrollActionToken.Value<JObject>();
        Assert.NotNull(scrollAction);
        Assert.Equal(2, scrollAction.Count);

        Assert.True(scrollAction.ContainsKey("type"));
        JToken? scrollActionType = scrollAction["type"];
        Assert.NotNull(scrollActionType);
        Assert.Equal(JTokenType.String, scrollActionType.Type);
        Assert.Equal("scrollIntoView", scrollActionType.Value<string>());
    }

    [Fact]
    public void TestCanSerializeParametersWithExplicitSourceId()
    {
        NoneSourceActions properties = new("my none source");
        Assert.Equal("my none source", properties.SourceId);

        string json = JsonSerializer.Serialize(properties);
        JObject serialized = JObject.Parse(json);
        Assert.Equal(3, serialized.Count);

        Assert.True(serialized.ContainsKey("id"));
        JToken? id = serialized["id"];
        Assert.NotNull(id);
        Assert.Equal(JTokenType.String, id.Type);
        Assert.Equal("my none source", id.Value<string>());

        Assert.True(serialized.ContainsKey("type"));
        Assert.Equal("none", serialized["type"]!.Value<string>());
    }

    [Fact]
    public void TestDefaultConstructorGeneratesUniqueSourceIds()
    {
        NoneSourceActions first = new();
        NoneSourceActions second = new();
        Assert.False(string.IsNullOrEmpty(first.SourceId));
        Assert.NotEqual(first.SourceId, second.SourceId);
    }

    [Fact]
    public void TestCanSetSourceId()
    {
        NoneSourceActions properties = new("mySource") { SourceId = "myOtherSource" };
        string json = JsonSerializer.Serialize(properties);
        JObject serialized = JObject.Parse(json);
        Assert.Equal(3, serialized.Count);

        Assert.True(serialized.ContainsKey("type"));
        JToken? type = serialized["type"];
        Assert.NotNull(type);
        Assert.Equal(JTokenType.String, type.Type);
        Assert.Equal("none", type.Value<string>());

        Assert.True(serialized.ContainsKey("actions"));
        JArray? actions = serialized["actions"] as JArray;
        Assert.NotNull(actions);
        Assert.Empty(actions);

        Assert.True(serialized.ContainsKey("id"));
        JToken? id = serialized["id"];
        Assert.NotNull(id);
        Assert.Equal(JTokenType.String, id.Type);
        Assert.Equal("myOtherSource", id.Value<string>());
    }
}
