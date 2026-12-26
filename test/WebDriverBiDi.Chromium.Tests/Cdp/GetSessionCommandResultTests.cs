namespace WebDriverBiDi.Chromium.Cdp;

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

public class GetSessionCommandResultTests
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
                        "session": "mySession"
                      }
                      """;
        GetSessionCommandResult? result = JsonSerializer.Deserialize<GetSessionCommandResult>(json, this.options);
        Assert.NotNull(result);
        Assert.Equal("mySession", result.SessionId);
    }

    [Fact]
    public void TestCopySemantics()
    {
        string json = """
                      {
                        "session": "mySession"
                      }
                      """;
        GetSessionCommandResult? result = JsonSerializer.Deserialize<GetSessionCommandResult>(json, this.options);
        Assert.NotNull(result);
        GetSessionCommandResult copy = result with { };
        Assert.Equal(result, copy);
    }

    [Fact]
    public void TestDeserializingWithMissingSession()
    {
        string json = "{}";
        GetSessionCommandResult? result = JsonSerializer.Deserialize<GetSessionCommandResult>(json, this.options);
        Assert.NotNull(result);
        Assert.Null(result.SessionId);
    }

    [Fact]
    public void TestDeserializingWithInvalidSessionTypeThrows()
    {
        string json = """
                      {
                        "session": {}
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<GetSessionCommandResult>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullSession()
    {
        string json = """
                      {
                        "session": null
                      }
                      """;
        GetSessionCommandResult? result = JsonSerializer.Deserialize<GetSessionCommandResult>(json, this.options);
        Assert.NotNull(result);
        Assert.Null(result.SessionId);
    }
}
