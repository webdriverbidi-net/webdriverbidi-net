namespace WebDriverBiDi.Firefox.Debugging;

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using WebDriverBiDi.Script;

public class CallFrameScopeTests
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
                        "type": "function",
                        "variables": { "count": { "type": "number", "value": 21 } }
                      }
                      """;
        CallFrameScope? scope = JsonSerializer.Deserialize<CallFrameScope>(json, this.options);
        Assert.NotNull(scope);
        Assert.Equal("function", scope.ScopeType);
        KeyValuePair<string, ScopeVariable> variable = Assert.Single(scope.Variables);
        Assert.Equal("count", variable.Key);
        Assert.Equal(21, Assert.IsType<NumberRemoteValue>(variable.Value.Value).Value);
    }

    [Fact]
    public void TestCopySemantics()
    {
        string json = """
                      {
                        "type": "function",
                        "variables": { "count": { "type": "number", "value": 21 } }
                      }
                      """;
        CallFrameScope? scope = JsonSerializer.Deserialize<CallFrameScope>(json, this.options);
        Assert.NotNull(scope);
        CallFrameScope copy = scope with { };
        Assert.Equal(scope, copy);
    }

    [Fact]
    public void TestDeserializingWithMissingTypeThrows()
    {
        string json = """
                      {
                        "variables": { "count": { "type": "number", "value": 21 } }
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<CallFrameScope>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithInvalidTypeTypeThrows()
    {
        string json = """
                      {
                        "type": {},
                        "variables": { "count": { "type": "number", "value": 21 } }
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<CallFrameScope>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullTypeThrows()
    {
        string json = """
                      {
                        "type": null,
                        "variables": { "count": { "type": "number", "value": 21 } }
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<CallFrameScope>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithMissingVariablesThrows()
    {
        string json = """
                      {
                        "type": "function"
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<CallFrameScope>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithInvalidVariablesTypeThrows()
    {
        string json = """
                      {
                        "type": "function",
                        "variables": "invalid"
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<CallFrameScope>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullVariablesThrows()
    {
        string json = """
                      {
                        "type": "function",
                        "variables": null
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<CallFrameScope>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullVariableThrows()
    {
        string json = """
                      {
                        "type": "function",
                        "variables": { "count": null }
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<CallFrameScope>(json, this.options));
    }
}
