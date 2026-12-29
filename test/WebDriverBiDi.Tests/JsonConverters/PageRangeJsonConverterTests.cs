namespace WebDriverBiDi.JsonConverters;

using System.Text.Json;
using System.Text.Json.Serialization;
using WebDriverBiDi.BrowsingContext;

public partial class PageRangeJsonConverterTests
{
    [Fact]
    public void TestCanSerializeStringRange()
    {
        PageRange range = "3-5";
        Assert.Equal("\"3-5\"", JsonSerializer.Serialize(range));
    }

    [Fact]
    public void TestCanSerializeNumericRange()
    {
        PageRange range = ulong.MaxValue;
        Assert.Equal("18446744073709551615", JsonSerializer.Serialize(range));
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
        Assert.Equal("\"3-5\"", JsonSerializer.Serialize(range, typeof(PageRange), ConsumerJsonContext.Default));
    }

    [JsonSerializable(typeof(PageRange))]
    private sealed partial class ConsumerJsonContext : JsonSerializerContext
    {
    }
}
