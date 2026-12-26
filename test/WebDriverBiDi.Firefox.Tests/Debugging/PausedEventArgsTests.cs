namespace WebDriverBiDi.Firefox.Debugging;

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

public class PausedEventArgsTests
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
                        "context": "myContext",
                        "url": "https://example.com/script.js",
                        "line": 10,
                        "column": 4,
                        "callFrames": [{ "callFrameId": "myFrame", "functionName": "work", "location": { "url": "https://example.com/script.js", "line": 10, "column": 4 }, "scopeChain": [] }]
                      }
                      """;
        PausedEventArgs? eventArgs = JsonSerializer.Deserialize<PausedEventArgs>(json, this.options);
        Assert.NotNull(eventArgs);
        Assert.Equal("myContext", eventArgs.BrowsingContextId);
        Assert.Equal("https://example.com/script.js", eventArgs.Url);
        Assert.Equal(10UL, eventArgs.LineNumber);
        Assert.Equal(4UL, eventArgs.ColumnNumber);
        Assert.Equal("myFrame", Assert.Single(eventArgs.CallFrames).CallFrameId);
    }

    [Fact]
    public void TestCopySemantics()
    {
        string json = """
                      {
                        "context": "myContext",
                        "url": "https://example.com/script.js",
                        "line": 10,
                        "column": 4,
                        "callFrames": [{ "callFrameId": "myFrame", "functionName": "work", "location": { "url": "https://example.com/script.js", "line": 10, "column": 4 }, "scopeChain": [] }]
                      }
                      """;
        PausedEventArgs? eventArgs = JsonSerializer.Deserialize<PausedEventArgs>(json, this.options);
        Assert.NotNull(eventArgs);
        PausedEventArgs copy = eventArgs with { };
        Assert.Equal(eventArgs, copy);
    }

    [Fact]
    public void TestDeserializingWithMissingContextThrows()
    {
        string json = """
                      {
                        "url": "https://example.com/script.js",
                        "line": 10,
                        "column": 4,
                        "callFrames": [{ "callFrameId": "myFrame", "functionName": "work", "location": { "url": "https://example.com/script.js", "line": 10, "column": 4 }, "scopeChain": [] }]
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<PausedEventArgs>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithInvalidContextTypeThrows()
    {
        string json = """
                      {
                        "context": {},
                        "url": "https://example.com/script.js",
                        "line": 10,
                        "column": 4,
                        "callFrames": [{ "callFrameId": "myFrame", "functionName": "work", "location": { "url": "https://example.com/script.js", "line": 10, "column": 4 }, "scopeChain": [] }]
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<PausedEventArgs>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullContextThrows()
    {
        string json = """
                      {
                        "context": null,
                        "url": "https://example.com/script.js",
                        "line": 10,
                        "column": 4,
                        "callFrames": [{ "callFrameId": "myFrame", "functionName": "work", "location": { "url": "https://example.com/script.js", "line": 10, "column": 4 }, "scopeChain": [] }]
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<PausedEventArgs>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithMissingUrlThrows()
    {
        string json = """
                      {
                        "context": "myContext",
                        "line": 10,
                        "column": 4,
                        "callFrames": [{ "callFrameId": "myFrame", "functionName": "work", "location": { "url": "https://example.com/script.js", "line": 10, "column": 4 }, "scopeChain": [] }]
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<PausedEventArgs>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithInvalidUrlTypeThrows()
    {
        string json = """
                      {
                        "context": "myContext",
                        "url": {},
                        "line": 10,
                        "column": 4,
                        "callFrames": [{ "callFrameId": "myFrame", "functionName": "work", "location": { "url": "https://example.com/script.js", "line": 10, "column": 4 }, "scopeChain": [] }]
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<PausedEventArgs>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullUrlThrows()
    {
        string json = """
                      {
                        "context": "myContext",
                        "url": null,
                        "line": 10,
                        "column": 4,
                        "callFrames": [{ "callFrameId": "myFrame", "functionName": "work", "location": { "url": "https://example.com/script.js", "line": 10, "column": 4 }, "scopeChain": [] }]
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<PausedEventArgs>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithMissingLineThrows()
    {
        string json = """
                      {
                        "context": "myContext",
                        "url": "https://example.com/script.js",
                        "column": 4,
                        "callFrames": [{ "callFrameId": "myFrame", "functionName": "work", "location": { "url": "https://example.com/script.js", "line": 10, "column": 4 }, "scopeChain": [] }]
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<PausedEventArgs>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithInvalidLineTypeThrows()
    {
        string json = """
                      {
                        "context": "myContext",
                        "url": "https://example.com/script.js",
                        "line": "invalid",
                        "column": 4,
                        "callFrames": [{ "callFrameId": "myFrame", "functionName": "work", "location": { "url": "https://example.com/script.js", "line": 10, "column": 4 }, "scopeChain": [] }]
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<PausedEventArgs>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullLineThrows()
    {
        string json = """
                      {
                        "context": "myContext",
                        "url": "https://example.com/script.js",
                        "line": null,
                        "column": 4,
                        "callFrames": [{ "callFrameId": "myFrame", "functionName": "work", "location": { "url": "https://example.com/script.js", "line": 10, "column": 4 }, "scopeChain": [] }]
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<PausedEventArgs>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithMissingColumnThrows()
    {
        string json = """
                      {
                        "context": "myContext",
                        "url": "https://example.com/script.js",
                        "line": 10,
                        "callFrames": [{ "callFrameId": "myFrame", "functionName": "work", "location": { "url": "https://example.com/script.js", "line": 10, "column": 4 }, "scopeChain": [] }]
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<PausedEventArgs>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithInvalidColumnTypeThrows()
    {
        string json = """
                      {
                        "context": "myContext",
                        "url": "https://example.com/script.js",
                        "line": 10,
                        "column": "invalid",
                        "callFrames": [{ "callFrameId": "myFrame", "functionName": "work", "location": { "url": "https://example.com/script.js", "line": 10, "column": 4 }, "scopeChain": [] }]
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<PausedEventArgs>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullColumnThrows()
    {
        string json = """
                      {
                        "context": "myContext",
                        "url": "https://example.com/script.js",
                        "line": 10,
                        "column": null,
                        "callFrames": [{ "callFrameId": "myFrame", "functionName": "work", "location": { "url": "https://example.com/script.js", "line": 10, "column": 4 }, "scopeChain": [] }]
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<PausedEventArgs>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithMissingCallFramesThrows()
    {
        string json = """
                      {
                        "context": "myContext",
                        "url": "https://example.com/script.js",
                        "line": 10,
                        "column": 4
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<PausedEventArgs>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithInvalidCallFramesTypeThrows()
    {
        string json = """
                      {
                        "context": "myContext",
                        "url": "https://example.com/script.js",
                        "line": 10,
                        "column": 4,
                        "callFrames": "invalid"
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<PausedEventArgs>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullCallFramesElementThrows()
    {
        string json = """
                      {
                        "context": "myContext",
                        "url": "https://example.com/script.js",
                        "line": 10,
                        "column": 4,
                        "callFrames": [null]
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<PausedEventArgs>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullCallFramesThrows()
    {
        string json = """
                      {
                        "context": "myContext",
                        "url": "https://example.com/script.js",
                        "line": 10,
                        "column": 4,
                        "callFrames": null
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<PausedEventArgs>(json, this.options));
    }
}
