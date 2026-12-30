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

    [Fact]
    public void TestUnpairedSurrogatesAreKept()
    {
        string json = """{ "result": { "\ud800": "a\udc00" } }""";
        SendCommandCommandResult? result = JsonSerializer.Deserialize<SendCommandCommandResult>(json, this.options);
        Assert.NotNull(result);
        KeyValuePair<string, object?> entry = Assert.Single(result.Result);
        Assert.Equal("\ud800", entry.Key);
        Assert.Equal("a\udc00", entry.Value);
    }

    [Theory]
    [InlineData("""{ "text": "?" }""")]
    [InlineData("""{ "?": "text" }""")]
    [InlineData("""{ "text": "\ud800?" }""")]
    [InlineData("""{ "\ud800?": "text" }""")]
    public void TestInvalidUtf8CanBeReadOnlyAsJson(string payload)
    {
        // The question mark stands for a byte that is never valid in UTF-8.
        byte[] payloadBytes = Encoding.UTF8.GetBytes(payload).Select(value => value == (byte)'?' ? (byte)0xFF : value).ToArray();
        byte[] json = [.. """{ "result": """u8, .. payloadBytes, .. """ }"""u8];
        SendCommandCommandResult? result = JsonSerializer.Deserialize<SendCommandCommandResult>(json, this.options);
        Assert.NotNull(result);
        Assert.Throws<WebDriverBiDiSerializationException>(() => result.Result);
        Assert.Equal(payloadBytes, result.ResultJson.ToArray());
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
    [InlineData("""{ "text": "?" }""")]
    public void TestToStringDoesNotDecodeResult(string payload)
    {
        // Decoding the second payload throws, and printing a result, as logging it does, must not.
        // The question mark stands for a byte that is never valid in UTF-8.
        byte[] json = Encoding.UTF8.GetBytes($$"""{ "result": {{payload}}, "session": "mySession" }""").Select(value => value == (byte)'?' ? (byte)0xFF : value).ToArray();
        SendCommandCommandResult? result = JsonSerializer.Deserialize<SendCommandCommandResult>(json, this.options);
        Assert.NotNull(result);
        string printed = result.ToString();
        Assert.StartsWith("SendCommandCommandResult { IsError = False, ", printed, StringComparison.Ordinal);
        Assert.EndsWith($", ResultJson = System.ReadOnlyMemory<Byte>[{payload.Length}], SessionId = mySession }}", printed, StringComparison.Ordinal);
        Assert.DoesNotContain(" Result =", printed, StringComparison.Ordinal);
    }
}
