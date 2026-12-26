namespace WebDriverBiDi.Firefox.Debugging;

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

public class CallFrameLocationTests
{
    private readonly JsonSerializerOptions options = new()
    {
        RespectNullableAnnotations = true,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
    };

    [Fact]
    public void TestCanDeserialize()
    {
        string json = """
                      {
                        "url": "https://example.com/script.js",
                        "line": 10,
                        "column": 4
                      }
                      """;
        CallFrameLocation? location = JsonSerializer.Deserialize<CallFrameLocation>(json, this.options);
        Assert.NotNull(location);
        Assert.Equal("https://example.com/script.js", location.Url);
        Assert.Equal(10UL, location.LineNumber);
        Assert.Equal(4UL, location.ColumnNumber);
    }

    [Fact]
    public void TestCopySemantics()
    {
        string json = """
                      {
                        "url": "https://example.com/script.js",
                        "line": 10,
                        "column": 4
                      }
                      """;
        CallFrameLocation? location = JsonSerializer.Deserialize<CallFrameLocation>(json, this.options);
        Assert.NotNull(location);
        CallFrameLocation copy = location with { };
        Assert.Equal(location, copy);
    }

    [Fact]
    public void TestDeserializingWithMissingUrlThrows()
    {
        string json = """
                      {
                        "line": 10,
                        "column": 4
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<CallFrameLocation>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithInvalidUrlTypeThrows()
    {
        string json = """
                      {
                        "url": {},
                        "line": 10,
                        "column": 4
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<CallFrameLocation>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullUrlThrows()
    {
        string json = """
                      {
                        "url": null,
                        "line": 10,
                        "column": 4
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<CallFrameLocation>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithMissingLineThrows()
    {
        string json = """
                      {
                        "url": "https://example.com/script.js",
                        "column": 4
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<CallFrameLocation>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithInvalidLineTypeThrows()
    {
        string json = """
                      {
                        "url": "https://example.com/script.js",
                        "line": "invalid",
                        "column": 4
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<CallFrameLocation>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullLineThrows()
    {
        string json = """
                      {
                        "url": "https://example.com/script.js",
                        "line": null,
                        "column": 4
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<CallFrameLocation>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithMissingColumnThrows()
    {
        string json = """
                      {
                        "url": "https://example.com/script.js",
                        "line": 10
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<CallFrameLocation>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithInvalidColumnTypeThrows()
    {
        string json = """
                      {
                        "url": "https://example.com/script.js",
                        "line": 10,
                        "column": "invalid"
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<CallFrameLocation>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullColumnThrows()
    {
        string json = """
                      {
                        "url": "https://example.com/script.js",
                        "line": 10,
                        "column": null
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<CallFrameLocation>(json, this.options));
    }
}
