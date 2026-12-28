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
        SetBreakpointCommandParameters properties = new(10, "https://example.com/script.js");
        Assert.Equal("moz:debugging.setBreakpoint", properties.MethodName);
    }

    [Fact]
    public void TestCanSerializeParameters()
    {
        SetBreakpointCommandParameters properties = new(10, "https://example.com/script.js");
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
        SetBreakpointCommandParameters properties = new(10, "https://example.com/script.js") { ColumnNumber = 4 };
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

    [Fact]
    public void TestCanSerializeParametersWithChangedProperties()
    {
        SetBreakpointCommandParameters properties = new(10, "https://example.com/script.js")
        {
            LineNumber = 20,
            Url = "https://example.com/other.js",
        };
        JObject serialized = JObject.Parse(JsonSerializer.Serialize(properties, this.options));
        JObject? location = serialized["location"] as JObject;
        Assert.NotNull(location);
        Assert.Equal(2, location.Count);
        Assert.Equal(20UL, location["line"]?.Value<ulong>());
        Assert.Equal("https://example.com/other.js", location["url"]?.Value<string>());
    }
}
