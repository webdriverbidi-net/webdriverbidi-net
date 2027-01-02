namespace WebDriverBiDi.JsonConverters;

using System.Text.Json;
using Newtonsoft.Json.Linq;
using WebDriverBiDi.Network;
using WebDriverBiDi.Script;

public class NonNullElementListJsonConverterTests
{
    private static JsonSerializerOptions Options<T>()
        where T : class
    {
        return new JsonSerializerOptions { Converters = { new NonNullElementListJsonConverter<T>() } };
    }

    [Fact]
    public void TestDeserializingValidArray()
    {
        string json = """
                      [
                        { "name": "first", "value": { "type": "string", "value": "firstValue" } },
                        { "name": "second", "value": { "type": "string", "value": "secondValue" } }
                      ]
                      """;
        List<ReadOnlyHeader>? result = JsonSerializer.Deserialize<List<ReadOnlyHeader>>(json, Options<ReadOnlyHeader>());
        Assert.NotNull(result);
        Assert.Equal(2, result.Count);
        Assert.Equal("first", result[0].Name);
        Assert.Equal("second", result[1].Name);
    }

    [Fact]
    public void TestDeserializingValidEmptyArray()
    {
        List<ReadOnlyHeader>? result = JsonSerializer.Deserialize<List<ReadOnlyHeader>>("[]", Options<ReadOnlyHeader>());
        Assert.NotNull(result);
        Assert.Empty(result);
    }

    [Fact]
    public void TestDeserializingArrayWithNullElementThrows()
    {
        string json = """
                      [
                        { "name": "first", "value": { "type": "string", "value": "firstValue" } },
                        null
                      ]
                      """;
        JsonException exception = Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<List<ReadOnlyHeader>>(json, Options<ReadOnlyHeader>()));
        Assert.Contains("may not be null", exception.Message);
        Assert.Contains("ReadOnlyHeader", exception.Message);
    }

    [Fact]
    public void TestDeserializingArrayOfOnlyNullThrows()
    {
        JsonException exception = Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<List<ReadOnlyHeader>>("[null]", Options<ReadOnlyHeader>()));
        Assert.Contains("may not be null", exception.Message);
    }

    [Fact]
    public void TestDeserializingNonArrayThrows()
    {
        JsonException exception = Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<List<ReadOnlyHeader>>("\"not-an-array\"", Options<ReadOnlyHeader>()));
        Assert.Contains("must be an array", exception.Message);
        Assert.Contains("String", exception.Message);
    }

    [Fact]
    public void TestDeserializingInvalidElementThrows()
    {
        // An element that is neither null nor valid for the element type must still be rejected by the
        // element type's own deserialization, not silently skipped by this converter.
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<List<RemoteValue>>("[\"not-a-remote-value\"]", Options<RemoteValue>()));
    }

    [Fact]
    public void TestSerializingIsATransparentPassThrough()
    {
        // Writing must produce exactly what the elements would produce without the converter.
        List<Header> headers = [new Header("first", "firstValue")];
        string withConverter = JsonSerializer.Serialize(headers, Options<Header>());
        string withoutConverter = JsonSerializer.Serialize(headers);
        Assert.True(JToken.DeepEquals(JToken.Parse(withoutConverter), JToken.Parse(withConverter)), $"Expected {withoutConverter}, but got {withConverter}");
    }

    [Fact]
    public void TestSerializingStringList()
    {
        // A custom module may apply this converter to a type that is also sent, so it writes rather than
        // throwing as the library's inbound-only converters do.
        List<string> addresses = ["localhost", "127.0.0.1"];
        string json = JsonSerializer.Serialize(addresses, Options<string>());
        JArray serialized = JArray.Parse(json);
        Assert.Equal(2, serialized.Count);
        Assert.Equal(JTokenType.String, serialized[0].Type);
        Assert.Equal("localhost", serialized[0].Value<string>());
        Assert.Equal(JTokenType.String, serialized[1].Type);
        Assert.Equal("127.0.0.1", serialized[1].Value<string>());
    }

    [Fact]
    public void TestSerializingEmptyList()
    {
        string json = JsonSerializer.Serialize(new List<Header>(), Options<Header>());
        JArray serialized = JArray.Parse(json);
        Assert.Empty(serialized);
    }

    [Fact]
    public void TestRoundTripPreservesElements()
    {
        List<Header> headers =
        [
            new Header("first", "firstValue"),
            new Header("second", "secondValue"),
        ];
        string json = JsonSerializer.Serialize(headers, Options<Header>());
        List<ReadOnlyHeader>? result = JsonSerializer.Deserialize<List<ReadOnlyHeader>>(json, Options<ReadOnlyHeader>());
        Assert.NotNull(result);
        Assert.Equal(2, result.Count);
        Assert.Equal("first", result[0].Name);
        Assert.Equal("second", result[1].Name);
    }

    [Fact]
    public void TestDeserializingNullListIsHandledByTheSerializer()
    {
        // A null for the list itself, rather than for an element, is the serializer's business: it
        // short-circuits before the converter is invoked, so a nullable member stays null.
        Assert.Null(JsonSerializer.Deserialize<List<ReadOnlyHeader>>("null", Options<ReadOnlyHeader>()));
    }
}
