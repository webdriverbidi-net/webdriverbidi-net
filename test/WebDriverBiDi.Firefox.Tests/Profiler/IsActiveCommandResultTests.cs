namespace WebDriverBiDi.Firefox.Profiler;

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

public class IsActiveCommandResultTests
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
                        "active": true
                      }
                      """;
        IsActiveCommandResult? result = JsonSerializer.Deserialize<IsActiveCommandResult>(json, this.options);
        Assert.NotNull(result);
        Assert.True(result.IsActive);
    }

    [Fact]
    public void TestDeserializingWithMissingActiveThrows()
    {
        string json = "{}";
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<IsActiveCommandResult>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullActiveThrows()
    {
        string json = """
                      {
                        "active": null
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<IsActiveCommandResult>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithInvalidActiveTypeThrows()
    {
        string json = """
                      {
                        "active": "invalid"
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<IsActiveCommandResult>(json, this.options));
    }

    [Fact]
    public void TestCopySemantics()
    {
        string json = """
                      {
                        "active": true
                      }
                      """;
        IsActiveCommandResult? result = JsonSerializer.Deserialize<IsActiveCommandResult>(json, this.options);
        Assert.NotNull(result);
        IsActiveCommandResult copy = result with { };
        Assert.Equal(result, copy);
    }
}
