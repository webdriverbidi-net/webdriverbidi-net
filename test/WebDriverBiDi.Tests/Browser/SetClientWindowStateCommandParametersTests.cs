namespace WebDriverBiDi.Browser;

using System.Text.Json;
using Newtonsoft.Json.Linq;

public class SetClientWindowStateCommandParametersTests
{
    [Fact]
    public void TestCommandName()
    {
        SetClientWindowStateCommandParameters namedParameters = new SetClientWindowStateNamedCommandParameters("myWindowId", ClientWindowNamedState.Maximized);
        Assert.Equal("browser.setClientWindowState", namedParameters.MethodName);
        SetClientWindowStateCommandParameters rectParameters = new SetClientWindowStateRectCommandParameters("myWindowId");
        Assert.Equal("browser.setClientWindowState", rectParameters.MethodName);
    }

    [Fact]
    public void TestCanSerializeRectParameters()
    {
        SetClientWindowStateRectCommandParameters properties = new("myWindowId");
        string json = JsonSerializer.Serialize(properties);
        JObject serialized = JObject.Parse(json);
        Assert.Equal(2, serialized.Count);

        Assert.True(serialized.ContainsKey("clientWindow"));
        JToken? clientWindow = serialized["clientWindow"];
        Assert.NotNull(clientWindow);
        Assert.Equal(JTokenType.String, clientWindow.Type);
        Assert.Equal("myWindowId", clientWindow.Value<string>());

        Assert.True(serialized.ContainsKey("state"));
        JToken? state = serialized["state"];
        Assert.NotNull(state);
        Assert.Equal(JTokenType.String, state.Type);
        Assert.Equal("normal", state.Value<string>());
    }

    [Fact]
    public void TestCanSerializeRectParametersWithSpecifiedSizeAndLocation()
    {
        SetClientWindowStateRectCommandParameters properties = new("myWindowId")
        {
            X = 100,
            Y = 200,
            Width = 300,
            Height = 400,
        };
        string json = JsonSerializer.Serialize(properties);
        JObject serialized = JObject.Parse(json);
        Assert.Equal(6, serialized.Count);

        Assert.True(serialized.ContainsKey("clientWindow"));
        JToken? clientWindow = serialized["clientWindow"];
        Assert.NotNull(clientWindow);
        Assert.Equal(JTokenType.String, clientWindow.Type);
        Assert.Equal("myWindowId", clientWindow.Value<string>());

        Assert.True(serialized.ContainsKey("state"));
        JToken? state = serialized["state"];
        Assert.NotNull(state);
        Assert.Equal(JTokenType.String, state.Type);
        Assert.Equal("normal", state.Value<string>());

        Assert.True(serialized.ContainsKey("x"));
        JToken? x = serialized["x"];
        Assert.NotNull(x);
        Assert.Equal(JTokenType.Integer, x.Type);
        Assert.Equal(100UL, x.Value<ulong>());

        Assert.True(serialized.ContainsKey("y"));
        JToken? y = serialized["y"];
        Assert.NotNull(y);
        Assert.Equal(JTokenType.Integer, y.Type);
        Assert.Equal(200UL, y.Value<ulong>());

        Assert.True(serialized.ContainsKey("width"));
        JToken? width = serialized["width"];
        Assert.NotNull(width);
        Assert.Equal(JTokenType.Integer, width.Type);
        Assert.Equal(300UL, width.Value<ulong>());

        Assert.True(serialized.ContainsKey("height"));
        JToken? height = serialized["height"];
        Assert.NotNull(height);
        Assert.Equal(JTokenType.Integer, height.Type);
        Assert.Equal(400UL, height.Value<ulong>());
    }

    [Theory]
    [InlineData(ClientWindowNamedState.Fullscreen, "fullscreen")]
    [InlineData(ClientWindowNamedState.Maximized, "maximized")]
    [InlineData(ClientWindowNamedState.Minimized, "minimized")]
    public void TestCanSerializeNamedParameters(ClientWindowNamedState namedState, string expected)
    {
        SetClientWindowStateNamedCommandParameters properties = new("myWindowId", namedState);
        string json = JsonSerializer.Serialize(properties);
        JObject serialized = JObject.Parse(json);
        Assert.Equal(2, serialized.Count);

        Assert.True(serialized.ContainsKey("clientWindow"));
        JToken? clientWindow = serialized["clientWindow"];
        Assert.NotNull(clientWindow);
        Assert.Equal(JTokenType.String, clientWindow.Type);
        Assert.Equal("myWindowId", clientWindow.Value<string>());

        Assert.True(serialized.ContainsKey("state"));
        JToken? state = serialized["state"];
        Assert.NotNull(state);
        Assert.Equal(JTokenType.String, state.Type);
        Assert.Equal(expected, state.Value<string>());
    }

    [Fact]
    public void TestCanModifyPropertiesInNamedParameters()
    {
        SetClientWindowStateNamedCommandParameters properties = new("myWindowId", ClientWindowNamedState.Maximized)
        {
            ClientWindowId = "myOtherWindowId",
            State = ClientWindowNamedState.Minimized,
        };
        string json = JsonSerializer.Serialize(properties);
        JObject serialized = JObject.Parse(json);
        Assert.Equal(2, serialized.Count);

        Assert.True(serialized.ContainsKey("clientWindow"));
        JToken? clientWindow = serialized["clientWindow"];
        Assert.NotNull(clientWindow);
        Assert.Equal(JTokenType.String, clientWindow.Type);
        Assert.Equal("myOtherWindowId", clientWindow.Value<string>());

        Assert.True(serialized.ContainsKey("state"));
        JToken? state = serialized["state"];
        Assert.NotNull(state);
        Assert.Equal(JTokenType.String, state.Type);
        Assert.Equal("minimized", state.Value<string>());
    }
}
