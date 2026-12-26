namespace WebDriverBiDi.Chromium.Cdp;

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
}
