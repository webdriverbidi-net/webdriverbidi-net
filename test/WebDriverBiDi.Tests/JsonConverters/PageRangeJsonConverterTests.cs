namespace WebDriverBiDi.JsonConverters;

using System.Text.Json;
using System.Text.Json.Serialization;
using Newtonsoft.Json.Linq;
using WebDriverBiDi.BrowsingContext;

public partial class PageRangeJsonConverterTests
{
    [Fact]
    public void TestCanSerializeStringRange()
    {
        PageRange range = "3-5";
        string json = JsonSerializer.Serialize(range);
        JToken serialized = JToken.Parse(json);
        Assert.Equal(JTokenType.String, serialized.Type);
        Assert.Equal("3-5", serialized.Value<string>());
    }

    [Fact]
    public void TestCanSerializeNumericRange()
    {
        PageRange range = ulong.MaxValue;
        string json = JsonSerializer.Serialize(range);
        JToken serialized = JToken.Parse(json);
        Assert.Equal(JTokenType.Integer, serialized.Type);
        Assert.Equal(ulong.MaxValue, (ulong)serialized);
    }

    [Fact]
    public void TestDeserializingRangeThrows()
    {
        Assert.Throws<NotSupportedException>(() => JsonSerializer.Deserialize<PageRange>("1"));
    }

    [Fact]
    public void TestCanSerializeRangeWithConsumerSourceGeneratedContext()
    {
        // The generator runs in this assembly, which sees only the library's public API, as a consumer's does.
        PageRange range = "3-5";
        string json = JsonSerializer.Serialize(range, typeof(PageRange), ConsumerJsonContext.Default);
        JToken serialized = JToken.Parse(json);
        Assert.Equal(JTokenType.String, serialized.Type);
        Assert.Equal("3-5", serialized.Value<string>());
    }

    [JsonSerializable(typeof(PageRange))]
    private sealed partial class ConsumerJsonContext : JsonSerializerContext
    {
    }
}
