namespace WebDriverBiDi.Firefox.Debugging;

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

public class CallFrameTests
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
                        "callFrameId": "myFrame",
                        "functionName": "work",
                        "location": { "url": "https://example.com/script.js", "line": 10, "column": 4 },
                        "scopeChain": [{ "type": "function", "variables": {} }]
                      }
                      """;
        CallFrame? callFrame = JsonSerializer.Deserialize<CallFrame>(json, this.options);
        Assert.NotNull(callFrame);
        Assert.Equal("myFrame", callFrame.CallFrameId);
        Assert.Equal("work", callFrame.FunctionName);
        Assert.Equal(10UL, callFrame.Location.LineNumber);
        Assert.Equal("function", Assert.Single(callFrame.ScopeChain).ScopeType);
    }

    [Fact]
    public void TestCopySemantics()
    {
        string json = """
                      {
                        "callFrameId": "myFrame",
                        "functionName": "work",
                        "location": { "url": "https://example.com/script.js", "line": 10, "column": 4 },
                        "scopeChain": [{ "type": "function", "variables": {} }]
                      }
                      """;
        CallFrame? callFrame = JsonSerializer.Deserialize<CallFrame>(json, this.options);
        Assert.NotNull(callFrame);
        CallFrame copy = callFrame with { };
        Assert.Equal(callFrame, copy);
    }

    [Fact]
    public void TestDeserializingWithMissingCallFrameIdThrows()
    {
        string json = """
                      {
                        "functionName": "work",
                        "location": { "url": "https://example.com/script.js", "line": 10, "column": 4 },
                        "scopeChain": [{ "type": "function", "variables": {} }]
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<CallFrame>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithInvalidCallFrameIdTypeThrows()
    {
        string json = """
                      {
                        "callFrameId": {},
                        "functionName": "work",
                        "location": { "url": "https://example.com/script.js", "line": 10, "column": 4 },
                        "scopeChain": [{ "type": "function", "variables": {} }]
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<CallFrame>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullCallFrameIdThrows()
    {
        string json = """
                      {
                        "callFrameId": null,
                        "functionName": "work",
                        "location": { "url": "https://example.com/script.js", "line": 10, "column": 4 },
                        "scopeChain": [{ "type": "function", "variables": {} }]
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<CallFrame>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithMissingFunctionNameThrows()
    {
        string json = """
                      {
                        "callFrameId": "myFrame",
                        "location": { "url": "https://example.com/script.js", "line": 10, "column": 4 },
                        "scopeChain": [{ "type": "function", "variables": {} }]
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<CallFrame>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithInvalidFunctionNameTypeThrows()
    {
        string json = """
                      {
                        "callFrameId": "myFrame",
                        "functionName": {},
                        "location": { "url": "https://example.com/script.js", "line": 10, "column": 4 },
                        "scopeChain": [{ "type": "function", "variables": {} }]
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<CallFrame>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullFunctionNameThrows()
    {
        string json = """
                      {
                        "callFrameId": "myFrame",
                        "functionName": null,
                        "location": { "url": "https://example.com/script.js", "line": 10, "column": 4 },
                        "scopeChain": [{ "type": "function", "variables": {} }]
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<CallFrame>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithMissingLocationThrows()
    {
        string json = """
                      {
                        "callFrameId": "myFrame",
                        "functionName": "work",
                        "scopeChain": [{ "type": "function", "variables": {} }]
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<CallFrame>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithInvalidLocationTypeThrows()
    {
        string json = """
                      {
                        "callFrameId": "myFrame",
                        "functionName": "work",
                        "location": "invalid",
                        "scopeChain": [{ "type": "function", "variables": {} }]
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<CallFrame>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullLocationThrows()
    {
        string json = """
                      {
                        "callFrameId": "myFrame",
                        "functionName": "work",
                        "location": null,
                        "scopeChain": [{ "type": "function", "variables": {} }]
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<CallFrame>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithMissingScopeChainThrows()
    {
        string json = """
                      {
                        "callFrameId": "myFrame",
                        "functionName": "work",
                        "location": { "url": "https://example.com/script.js", "line": 10, "column": 4 }
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<CallFrame>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithInvalidScopeChainTypeThrows()
    {
        string json = """
                      {
                        "callFrameId": "myFrame",
                        "functionName": "work",
                        "location": { "url": "https://example.com/script.js", "line": 10, "column": 4 },
                        "scopeChain": "invalid"
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<CallFrame>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullScopeChainElementThrows()
    {
        string json = """
                      {
                        "callFrameId": "myFrame",
                        "functionName": "work",
                        "location": { "url": "https://example.com/script.js", "line": 10, "column": 4 },
                        "scopeChain": [null]
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<CallFrame>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullScopeChainThrows()
    {
        string json = """
                      {
                        "callFrameId": "myFrame",
                        "functionName": "work",
                        "location": { "url": "https://example.com/script.js", "line": 10, "column": 4 },
                        "scopeChain": null
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<CallFrame>(json, this.options));
    }
}
