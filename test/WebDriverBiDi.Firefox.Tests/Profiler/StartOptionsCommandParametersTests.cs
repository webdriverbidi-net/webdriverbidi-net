namespace WebDriverBiDi.Firefox.Profiler;

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Newtonsoft.Json.Linq;

public class StartOptionsCommandParametersTests
{
    private readonly JsonSerializerOptions options = new()
    {
        RespectNullableAnnotations = true,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
    };

    [Fact]
    public void TestCommandName()
    {
        StartOptionsCommandParameters properties = new(1000, 5);
        Assert.Equal("moz:profiler.start", properties.MethodName);
    }

    [Fact]
    public void TestCanSerializeParameters()
    {
        StartOptionsCommandParameters properties = new(1000, 5);
        string json = JsonSerializer.Serialize(properties, this.options);
        JObject serialized = JObject.Parse(json);
        Assert.Equal(4, serialized.Count);

        Assert.True(serialized.ContainsKey("entries"));
        JToken? entries = serialized["entries"];
        Assert.NotNull(entries);
        Assert.Equal(JTokenType.Integer, entries.Type);
        Assert.Equal(1000UL, entries.Value<ulong>());

        Assert.True(serialized.ContainsKey("interval"));
        JToken? interval = serialized["interval"];
        Assert.NotNull(interval);
        Assert.Equal(JTokenType.Integer, interval.Type);
        Assert.Equal(5UL, interval.Value<ulong>());

        Assert.True(serialized.ContainsKey("features"));
        JToken? features = serialized["features"];
        Assert.NotNull(features);
        Assert.Equal(JTokenType.Array, features.Type);
        Assert.Equal([], features.Values<string>());

        Assert.True(serialized.ContainsKey("threads"));
        JToken? threads = serialized["threads"];
        Assert.NotNull(threads);
        Assert.Equal(JTokenType.Array, threads.Type);
        Assert.Equal([], threads.Values<string>());
    }

    [Fact]
    public void TestCanSerializeParametersWithFeaturesAndThreads()
    {
        StartOptionsCommandParameters properties = new(1000, 5) { Features = { "js", "stackwalk" }, Threads = { "GeckoMain" } };
        string json = JsonSerializer.Serialize(properties, this.options);
        JObject serialized = JObject.Parse(json);
        Assert.Equal(4, serialized.Count);

        Assert.True(serialized.ContainsKey("entries"));
        JToken? entries = serialized["entries"];
        Assert.NotNull(entries);
        Assert.Equal(JTokenType.Integer, entries.Type);
        Assert.Equal(1000UL, entries.Value<ulong>());

        Assert.True(serialized.ContainsKey("interval"));
        JToken? interval = serialized["interval"];
        Assert.NotNull(interval);
        Assert.Equal(JTokenType.Integer, interval.Type);
        Assert.Equal(5UL, interval.Value<ulong>());

        Assert.True(serialized.ContainsKey("features"));
        JToken? features = serialized["features"];
        Assert.NotNull(features);
        Assert.Equal(JTokenType.Array, features.Type);
        Assert.Equal(["js", "stackwalk"], features.Values<string>());

        Assert.True(serialized.ContainsKey("threads"));
        JToken? threads = serialized["threads"];
        Assert.NotNull(threads);
        Assert.Equal(JTokenType.Array, threads.Type);
        Assert.Equal(["GeckoMain"], threads.Values<string>());
    }

    [Fact]
    public void TestCanSerializeParametersWithActiveBrowsingContext()
    {
        StartOptionsCommandParameters properties = new(1000, 5) { ActiveBrowsingContextId = "myContext" };
        string json = JsonSerializer.Serialize(properties, this.options);
        JObject serialized = JObject.Parse(json);
        Assert.Equal(5, serialized.Count);

        Assert.True(serialized.ContainsKey("entries"));
        JToken? entries = serialized["entries"];
        Assert.NotNull(entries);
        Assert.Equal(JTokenType.Integer, entries.Type);
        Assert.Equal(1000UL, entries.Value<ulong>());

        Assert.True(serialized.ContainsKey("interval"));
        JToken? interval = serialized["interval"];
        Assert.NotNull(interval);
        Assert.Equal(JTokenType.Integer, interval.Type);
        Assert.Equal(5UL, interval.Value<ulong>());

        Assert.True(serialized.ContainsKey("features"));
        JToken? features = serialized["features"];
        Assert.NotNull(features);
        Assert.Equal(JTokenType.Array, features.Type);
        Assert.Equal([], features.Values<string>());

        Assert.True(serialized.ContainsKey("threads"));
        JToken? threads = serialized["threads"];
        Assert.NotNull(threads);
        Assert.Equal(JTokenType.Array, threads.Type);
        Assert.Equal([], threads.Values<string>());

        Assert.True(serialized.ContainsKey("activeContext"));
        JToken? activeContext = serialized["activeContext"];
        Assert.NotNull(activeContext);
        Assert.Equal(JTokenType.String, activeContext.Type);
        Assert.Equal("myContext", activeContext.Value<string>());
    }
}
