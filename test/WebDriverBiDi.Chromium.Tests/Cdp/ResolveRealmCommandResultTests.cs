namespace WebDriverBiDi.Chromium.Cdp;

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

public class ResolveRealmCommandResultTests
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
                        "executionContextId": 7
                      }
                      """;
        ResolveRealmCommandResult? result = JsonSerializer.Deserialize<ResolveRealmCommandResult>(json, this.options);
        Assert.NotNull(result);
        Assert.Equal(7, result.ExecutionContextId);
    }

    [Fact]
    public void TestCopySemantics()
    {
        string json = """
                      {
                        "executionContextId": 7
                      }
                      """;
        ResolveRealmCommandResult? result = JsonSerializer.Deserialize<ResolveRealmCommandResult>(json, this.options);
        Assert.NotNull(result);
        ResolveRealmCommandResult copy = result with { };
        Assert.Equal(result, copy);
    }

    [Fact]
    public void TestDeserializingWithMissingExecutionContextIdThrows()
    {
        string json = "{}";
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ResolveRealmCommandResult>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithInvalidExecutionContextIdTypeThrows()
    {
        string json = """
                      {
                        "executionContextId": "invalid"
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ResolveRealmCommandResult>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullExecutionContextIdThrows()
    {
        string json = """
                      {
                        "executionContextId": null
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ResolveRealmCommandResult>(json, this.options));
    }
}
