namespace WebDriverBiDi.JsonConverters;

using System.Text.Json;
using WebDriverBiDi.BrowsingContext;

public class PageRangeJsonConverterTests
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
}
