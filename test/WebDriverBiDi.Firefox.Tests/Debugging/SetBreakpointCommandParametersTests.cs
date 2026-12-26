namespace WebDriverBiDi.Firefox.Debugging;

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Newtonsoft.Json.Linq;

public class SetBreakpointCommandParametersTests
{
    private readonly JsonSerializerOptions options = new()
    {
        RespectNullableAnnotations = true,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
    };

    [Fact]
    public void TestCommandName()
    {
        SetBreakpointCommandParameters properties = new(new BreakpointLocation("https://example.com/script.js", 10));
        Assert.Equal("moz:debugging.setBreakpoint", properties.MethodName);
    }

    [Fact]
    public void TestCanSerializeParameters()
    {
        SetBreakpointCommandParameters properties = new(new BreakpointLocation("https://example.com/script.js", 10));
        string json = JsonSerializer.Serialize(properties, this.options);
        JObject serialized = JObject.Parse(json);
        Assert.Single(serialized);

        Assert.True(serialized.ContainsKey("location"));
        JObject? location = serialized["location"] as JObject;
        Assert.NotNull(location);
        Assert.Equal(2, location.Count);

        Assert.True(location.ContainsKey("url"));
        JToken? url = location["url"];
        Assert.NotNull(url);
        Assert.Equal(JTokenType.String, url.Type);
        Assert.Equal("https://example.com/script.js", url.Value<string>());

        Assert.True(location.ContainsKey("line"));
        JToken? line = location["line"];
        Assert.NotNull(line);
        Assert.Equal(JTokenType.Integer, line.Type);
        Assert.Equal(10UL, line.Value<ulong>());
    }

    [Fact]
    public void TestCanSerializeParametersWithColumn()
    {
        SetBreakpointCommandParameters properties = new(new BreakpointLocation("https://example.com/script.js", 10) { ColumnNumber = 4 });
        string json = JsonSerializer.Serialize(properties, this.options);
        JObject serialized = JObject.Parse(json);
        Assert.Single(serialized);

        Assert.True(serialized.ContainsKey("location"));
        JObject? location = serialized["location"] as JObject;
        Assert.NotNull(location);
        Assert.Equal(3, location.Count);

        Assert.True(location.ContainsKey("url"));
        JToken? url = location["url"];
        Assert.NotNull(url);
        Assert.Equal(JTokenType.String, url.Type);
        Assert.Equal("https://example.com/script.js", url.Value<string>());

        Assert.True(location.ContainsKey("line"));
        JToken? line = location["line"];
        Assert.NotNull(line);
        Assert.Equal(JTokenType.Integer, line.Type);
        Assert.Equal(10UL, line.Value<ulong>());

        Assert.True(location.ContainsKey("column"));
        JToken? column = location["column"];
        Assert.NotNull(column);
        Assert.Equal(JTokenType.Integer, column.Type);
        Assert.Equal(4UL, column.Value<ulong>());
    }
}
