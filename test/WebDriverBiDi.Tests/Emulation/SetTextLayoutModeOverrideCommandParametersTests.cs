namespace WebDriverBiDi.Emulation;

using System.Text.Json;
using Newtonsoft.Json.Linq;

public class SetTextLayoutModeOverrideCommandParametersTests
{
    [Fact]
    public void TestCommandName()
    {
        SetTextLayoutModeOverrideCommandParameters properties = new();
        Assert.Equal("emulation.setTextLayoutModeOverride", properties.MethodName);
    }

    [Fact]
    public void TestCanSerializeParameters()
    {
        SetTextLayoutModeOverrideCommandParameters properties = new();
        string json = JsonSerializer.Serialize(properties);
        JObject serialized = JObject.Parse(json);
        Assert.Single(serialized);

        Assert.True(serialized.ContainsKey("textLayoutMode"));
        JToken? textLayoutMode = serialized["textLayoutMode"];
        Assert.NotNull(textLayoutMode);
        Assert.Equal(JTokenType.Null, textLayoutMode.Type);
    }

    [Fact]
    public void TestCanSerializeParametersWithMobile()
    {
        SetTextLayoutModeOverrideCommandParameters properties = new()
        {
            TextLayoutMode = TextLayoutMode.Mobile,
        };
        string json = JsonSerializer.Serialize(properties);
        JObject serialized = JObject.Parse(json);
        Assert.Single(serialized);

        Assert.True(serialized.ContainsKey("textLayoutMode"));
        JToken? textLayoutMode = serialized["textLayoutMode"];
        Assert.NotNull(textLayoutMode);
        Assert.Equal(JTokenType.String, textLayoutMode.Type);
        Assert.Equal("mobile", textLayoutMode.Value<string>());
    }

    [Fact]
    public void TestCanSerializePropertiesWithContexts()
    {
        SetTextLayoutModeOverrideCommandParameters properties = new()
        {
            BrowsingContextIds =
            {
                "context1",
                "context2",
            }
        };
        string json = JsonSerializer.Serialize(properties);
        JObject serialized = JObject.Parse(json);
        Assert.Equal(2, serialized.Count);

        Assert.True(serialized.ContainsKey("textLayoutMode"));
        JToken? textLayoutMode = serialized["textLayoutMode"];
        Assert.NotNull(textLayoutMode);
        Assert.Equal(JTokenType.Null, textLayoutMode.Type);

        Assert.True(serialized.ContainsKey("contexts"));
        JToken? contextsToken = serialized["contexts"];
        Assert.NotNull(contextsToken);
        Assert.Equal(JTokenType.Array, contextsToken.Type);
        JArray? contextsArray = contextsToken.Value<JArray>();
        Assert.NotNull(contextsArray);
        Assert.Equal(2, contextsArray.Count);
        Assert.Equal(JTokenType.String, contextsArray[0].Type);
        Assert.Equal("context1", contextsArray[0].Value<string>());
        Assert.Equal(JTokenType.String, contextsArray[1].Type);
        Assert.Equal("context2", contextsArray[1].Value<string>());
    }

    [Fact]
    public void TestCanSerializePropertiesWithUserContexts()
    {
        SetTextLayoutModeOverrideCommandParameters properties = new()
        {
            UserContextIds =
            {
                "userContext1",
                "userContext2",
            }
        };
        string json = JsonSerializer.Serialize(properties);
        JObject serialized = JObject.Parse(json);
        Assert.Equal(2, serialized.Count);

        Assert.True(serialized.ContainsKey("textLayoutMode"));
        JToken? textLayoutMode = serialized["textLayoutMode"];
        Assert.NotNull(textLayoutMode);
        Assert.Equal(JTokenType.Null, textLayoutMode.Type);

        Assert.True(serialized.ContainsKey("userContexts"));
        JToken? userContextsToken = serialized["userContexts"];
        Assert.NotNull(userContextsToken);
        Assert.Equal(JTokenType.Array, userContextsToken.Type);
        JArray? userContextsArray = userContextsToken.Value<JArray>();
        Assert.NotNull(userContextsArray);
        Assert.Equal(2, userContextsArray.Count);
        Assert.Equal(JTokenType.String, userContextsArray[0].Type);
        Assert.Equal("userContext1", userContextsArray[0].Value<string>());
        Assert.Equal(JTokenType.String, userContextsArray[1].Type);
        Assert.Equal("userContext2", userContextsArray[1].Value<string>());
    }

    [Fact]
    public void TestCanGetResetParameters()
    {
        SetTextLayoutModeOverrideCommandParameters properties = SetTextLayoutModeOverrideCommandParameters.ResetTextLayoutModeOverride;
        Assert.NotNull(properties);

        Assert.Null(properties.TextLayoutMode);
        Assert.Empty(properties.BrowsingContextIds);
        Assert.Empty(properties.UserContextIds);
    }

    [Fact]
    public void TestResetParametersPropertyReturnsNewInstance()
    {
        SetTextLayoutModeOverrideCommandParameters firstInstance = SetTextLayoutModeOverrideCommandParameters.ResetTextLayoutModeOverride;
        SetTextLayoutModeOverrideCommandParameters secondInstance = SetTextLayoutModeOverrideCommandParameters.ResetTextLayoutModeOverride;
        Assert.NotSame(secondInstance, firstInstance);
    }
}
