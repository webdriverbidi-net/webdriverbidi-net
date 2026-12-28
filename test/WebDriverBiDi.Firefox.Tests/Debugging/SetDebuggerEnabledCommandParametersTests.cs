namespace WebDriverBiDi.Firefox.Debugging;

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Newtonsoft.Json.Linq;

public class SetDebuggerEnabledCommandParametersTests
{
    private readonly JsonSerializerOptions options = new()
    {
        RespectNullableAnnotations = true,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
    };

    [Fact]
    public void TestCommandName()
    {
        SetDebuggerEnabledCommandParameters properties = new();
        Assert.Equal("moz:debugging.setDebuggerEnabled", properties.MethodName);
    }

    [Fact]
    public void TestCanSerializeParameters()
    {
        SetDebuggerEnabledCommandParameters properties = new();
        string json = JsonSerializer.Serialize(properties, this.options);
        JObject serialized = JObject.Parse(json);
        Assert.Single(serialized);

        Assert.True(serialized.ContainsKey("enabled"));
        JToken? enabled = serialized["enabled"];
        Assert.NotNull(enabled);
        Assert.Equal(JTokenType.Null, enabled.Type);
    }

    [Fact]
    public void TestCanSerializeParametersWithEnabledTrue()
    {
        SetDebuggerEnabledCommandParameters properties = new() { IsDebuggerEnabled = true };
        string json = JsonSerializer.Serialize(properties, this.options);
        JObject serialized = JObject.Parse(json);
        Assert.Single(serialized);

        Assert.True(serialized.ContainsKey("enabled"));
        JToken? enabled = serialized["enabled"];
        Assert.NotNull(enabled);
        Assert.Equal(JTokenType.Boolean, enabled.Type);
        Assert.True(enabled.Value<bool>());
    }

    [Fact]
    public void TestCanSerializeParametersWithEnabledFalse()
    {
        SetDebuggerEnabledCommandParameters properties = new() { IsDebuggerEnabled = false };
        string json = JsonSerializer.Serialize(properties, this.options);
        JObject serialized = JObject.Parse(json);
        Assert.Single(serialized);

        Assert.True(serialized.ContainsKey("enabled"));
        JToken? enabled = serialized["enabled"];
        Assert.NotNull(enabled);
        Assert.Equal(JTokenType.Boolean, enabled.Type);
        Assert.False(enabled.Value<bool>());
    }

    [Fact]
    public void TestCanSerializeParametersWithContexts()
    {
        SetDebuggerEnabledCommandParameters properties = new() { BrowsingContextIds = { "context1", "context2" } };
        string json = JsonSerializer.Serialize(properties, this.options);
        JObject serialized = JObject.Parse(json);
        Assert.Equal(2, serialized.Count);

        Assert.True(serialized.ContainsKey("enabled"));
        JToken? enabled = serialized["enabled"];
        Assert.NotNull(enabled);
        Assert.Equal(JTokenType.Null, enabled.Type);

        Assert.True(serialized.ContainsKey("contexts"));
        JToken? contexts = serialized["contexts"];
        Assert.NotNull(contexts);
        Assert.Equal(JTokenType.Array, contexts.Type);
        Assert.Equal(["context1", "context2"], contexts.Values<string>());
    }

    [Fact]
    public void TestCanSerializeParametersWithUserContexts()
    {
        SetDebuggerEnabledCommandParameters properties = new() { UserContextIds = { "userContext1", "userContext2" } };
        string json = JsonSerializer.Serialize(properties, this.options);
        JObject serialized = JObject.Parse(json);
        Assert.Equal(2, serialized.Count);

        Assert.True(serialized.ContainsKey("enabled"));
        JToken? enabled = serialized["enabled"];
        Assert.NotNull(enabled);
        Assert.Equal(JTokenType.Null, enabled.Type);

        Assert.True(serialized.ContainsKey("userContexts"));
        JToken? userContexts = serialized["userContexts"];
        Assert.NotNull(userContexts);
        Assert.Equal(JTokenType.Array, userContexts.Type);
        Assert.Equal(["userContext1", "userContext2"], userContexts.Values<string>());
    }

    [Fact]
    public void TestCanGetResetParameters()
    {
        SetDebuggerEnabledCommandParameters properties = SetDebuggerEnabledCommandParameters.ResetDebuggerEnabled;
        Assert.Null(properties.IsDebuggerEnabled);
        Assert.Empty(properties.BrowsingContextIds);
        Assert.Empty(properties.UserContextIds);
    }

    [Fact]
    public void TestResetParametersPropertyReturnsNewInstance()
    {
        SetDebuggerEnabledCommandParameters firstInstance = SetDebuggerEnabledCommandParameters.ResetDebuggerEnabled;
        SetDebuggerEnabledCommandParameters secondInstance = SetDebuggerEnabledCommandParameters.ResetDebuggerEnabled;
        Assert.NotSame(secondInstance, firstInstance);
    }
}
