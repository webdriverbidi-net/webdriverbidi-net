namespace WebDriverBiDi.JsonConverters;

using System.Text.Json;

public class ResponseStatusJsonConverterTests
{
    private readonly JsonSerializerOptions options = new() { Converters = { new ResponseStatusJsonConverter() } };

    [Theory]
    [InlineData("200", 200)]
    [InlineData("0", 0)]
    [InlineData("-1", 0)]
    public void TestDeserializingStatus(string json, ulong expected)
    {
        Assert.Equal(expected, JsonSerializer.Deserialize<ulong>(json, this.options));
    }

    [Theory]
    [InlineData("\"200\"")]
    [InlineData("1.5")]
    [InlineData("-1.5")]
    [InlineData("null")]
    public void TestDeserializingInvalidStatusThrows(string json)
    {
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ulong>(json, this.options));
    }

    [Fact]
    public void TestSerializingThrows()
    {
        Assert.Contains("does not support serialization", Assert.ThrowsAny<NotSupportedException>(() => JsonSerializer.Serialize(200UL, this.options)).Message);
    }
}
