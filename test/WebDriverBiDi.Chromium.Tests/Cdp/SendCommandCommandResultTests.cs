namespace WebDriverBiDi.Chromium.Cdp;

using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

public class SendCommandCommandResultTests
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
                        "result": { "product": "Chrome" },
                        "session": "mySession"
                      }
                      """;
        SendCommandCommandResult? result = JsonSerializer.Deserialize<SendCommandCommandResult>(json, this.options);
        Assert.NotNull(result);
        Assert.Equal("Chrome", Assert.Single(result.Result).Value);
        Assert.Equal("mySession", result.SessionId);
    }

    [Fact]
    public void TestCopySemantics()
    {
        string json = """
                      {
                        "result": { "product": "Chrome" },
                        "session": "mySession"
                      }
                      """;
        SendCommandCommandResult? result = JsonSerializer.Deserialize<SendCommandCommandResult>(json, this.options);
        Assert.NotNull(result);
        SendCommandCommandResult copy = result with { };
        Assert.Equal(result, copy);
    }

    [Fact]
    public void TestDeserializingWithMissingResultThrows()
    {
        string json = """
                      {
                        "session": "mySession"
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<SendCommandCommandResult>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithInvalidResultTypeThrows()
    {
        string json = """
                      {
                        "result": "invalid",
                        "session": "mySession"
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<SendCommandCommandResult>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullResultThrows()
    {
        string json = """
                      {
                        "result": null,
                        "session": "mySession"
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<SendCommandCommandResult>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithMissingSession()
    {
        string json = """
                      {
                        "result": { "product": "Chrome" }
                      }
                      """;
        SendCommandCommandResult? result = JsonSerializer.Deserialize<SendCommandCommandResult>(json, this.options);
        Assert.NotNull(result);
        Assert.Null(result.SessionId);
    }

    [Fact]
    public void TestDeserializingWithInvalidSessionTypeThrows()
    {
        string json = """
                      {
                        "result": { "product": "Chrome" },
                        "session": {}
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<SendCommandCommandResult>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullSession()
    {
        string json = """
                      {
                        "result": { "product": "Chrome" },
                        "session": null
                      }
                      """;
        SendCommandCommandResult? result = JsonSerializer.Deserialize<SendCommandCommandResult>(json, this.options);
        Assert.NotNull(result);
        Assert.Null(result.SessionId);
    }

    [Fact]
    public void TestResultJsonIsExactTextReceived()
    {
        string json = """{ "result": { "big": 18446744073709551616, "text": "\u00e9", "list": [1.0] } }""";
        SendCommandCommandResult? result = JsonSerializer.Deserialize<SendCommandCommandResult>(json, this.options);
        Assert.NotNull(result);
        Assert.Equal("""{ "big": 18446744073709551616, "text": "\u00e9", "list": [1.0] }""", Encoding.UTF8.GetString(result.ResultJson.ToArray()));
    }

    [Fact]
    public void TestCopyIsEqualWhenOnlyOneHasCreatedItsDictionary()
    {
        string json = """{ "result": { "name": "value" } }""";
        SendCommandCommandResult? result = JsonSerializer.Deserialize<SendCommandCommandResult>(json, this.options);
        Assert.NotNull(result);
        SendCommandCommandResult copy = result with { };
        Assert.Equal("value", copy.Result["name"]);
        Assert.Equal(result, copy);
        Assert.Same(copy.Result, result.Result);
    }

    [Theory]
    [InlineData("""{ "text": "\ud800" }""")]
    [InlineData("""{ "\ud800": "text" }""")]
    public void TestInvalidUnicodeCanBeReadOnlyAsJson(string payload)
    {
        string json = $$"""{ "result": {{payload}} }""";
        SendCommandCommandResult? result = JsonSerializer.Deserialize<SendCommandCommandResult>(json, this.options);
        Assert.NotNull(result);
        Assert.Throws<WebDriverBiDiSerializationException>(() => result.Result);
        Assert.Equal(payload, Encoding.UTF8.GetString(result.ResultJson.ToArray()));
    }

    [Fact]
    public void TestSerializingThrows()
    {
        string json = """{ "result": {} }""";
        SendCommandCommandResult? result = JsonSerializer.Deserialize<SendCommandCommandResult>(json, this.options);
        Assert.NotNull(result);
        Assert.Throws<NotSupportedException>(() => JsonSerializer.Serialize(result, this.options));
    }

    [Theory]
    [InlineData("""{ "text": "value" }""")]
    [InlineData("""{ "text": "\ud800" }""")]
    public void TestToStringDoesNotDecodeResult(string payload)
    {
        // Decoding the second payload throws, and printing a result, as logging it does, must not.
        string json = $$"""{ "result": {{payload}}, "session": "mySession" }""";
        SendCommandCommandResult? result = JsonSerializer.Deserialize<SendCommandCommandResult>(json, this.options);
        Assert.NotNull(result);
        string printed = result.ToString();
        Assert.StartsWith("SendCommandCommandResult { IsError = False, ", printed, StringComparison.Ordinal);
        Assert.EndsWith($", ResultJson = System.ReadOnlyMemory<Byte>[{payload.Length}], SessionId = mySession }}", printed, StringComparison.Ordinal);
        Assert.DoesNotContain(" Result =", printed, StringComparison.Ordinal);
    }
}
