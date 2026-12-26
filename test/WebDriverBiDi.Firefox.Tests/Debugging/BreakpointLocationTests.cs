namespace WebDriverBiDi.Firefox.Debugging;

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Newtonsoft.Json.Linq;

public class BreakpointLocationTests
{
    private readonly JsonSerializerOptions options = new()
    {
        RespectNullableAnnotations = true,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
    };

    [Fact]
    public void TestCanSerialize()
    {
        BreakpointLocation location = new("https://example.com/script.js", 10);
        JObject serialized = JObject.Parse(JsonSerializer.Serialize(location, this.options));
        Assert.Equal(2, serialized.Count);
        Assert.Equal("https://example.com/script.js", serialized["url"]?.Value<string>());
        Assert.Equal(10UL, serialized["line"]?.Value<ulong>());
    }

    [Fact]
    public void TestCanSerializeWithChangedProperties()
    {
        BreakpointLocation location = new("https://example.com/script.js", 10)
        {
            Url = "https://example.com/other.js",
            LineNumber = 20,
            ColumnNumber = 4,
        };
        JObject serialized = JObject.Parse(JsonSerializer.Serialize(location, this.options));
        Assert.Equal(3, serialized.Count);
        Assert.Equal("https://example.com/other.js", serialized["url"]?.Value<string>());
        Assert.Equal(20UL, serialized["line"]?.Value<ulong>());
        Assert.Equal(4UL, serialized["column"]?.Value<ulong>());
    }
}
