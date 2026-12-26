namespace WebDriverBiDi.JsonConverters;

using System.Text.Json;

public class ReceivedDataDictionaryJsonConverterTests
{
    private readonly JsonSerializerOptions options = new() { Converters = { new ReceivedDataDictionaryJsonConverter() } };

    [Fact]
    public void TestReadsObject()
    {
        ReceivedDataDictionary? dictionary = JsonSerializer.Deserialize<ReceivedDataDictionary>("""{"text":"value","flag":true,"whole":5,"fraction":2.5,"none":null,"nested":{"list":[1,{"inner":"x"}]}}""", this.options);

        Assert.NotNull(dictionary);
        Assert.Equal("value", dictionary["text"]);
        Assert.Equal(true, dictionary["flag"]);
        Assert.Equal(5L, dictionary["whole"]);
        Assert.Equal(2.5, dictionary["fraction"]);
        Assert.Null(dictionary["none"]);
        ReceivedDataList list = Assert.IsType<ReceivedDataList>(Assert.IsType<ReceivedDataDictionary>(dictionary["nested"])["list"]);
        Assert.Equal(1L, list[0]);
        Assert.Equal("x", Assert.IsType<ReceivedDataDictionary>(list[1])["inner"]);
    }

    [Fact]
    public void TestReadsEmptyObject()
    {
        Assert.Empty(JsonSerializer.Deserialize<ReceivedDataDictionary>("{}", this.options)!);
    }

    [Theory]
    [InlineData("[]", "StartArray")]
    [InlineData("\"text\"", "String")]
    [InlineData("7", "Number")]
    public void TestReadingOtherValueThrows(string json, string tokenType)
    {
        JsonException exception = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ReceivedDataDictionary>(json, this.options));
        Assert.Contains($"must be an object, but was {tokenType}", exception.Message);
    }

    [Fact]
    public void TestWritingThrows()
    {
        Assert.Throws<NotSupportedException>(() => JsonSerializer.Serialize(ReceivedDataDictionary.EmptyDictionary, this.options));
    }
}
