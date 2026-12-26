namespace WebDriverBiDi.Firefox.Profiler;

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

public class StopCommandResultTests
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
                        "path": "/downloads/profile.json"
                      }
                      """;
        StopCommandResult? result = JsonSerializer.Deserialize<StopCommandResult>(json, this.options);
        Assert.NotNull(result);
        Assert.Equal("/downloads/profile.json", result.ProfilePath);
    }

    [Fact]
    public void TestCopySemantics()
    {
        string json = """
                      {
                        "path": "/downloads/profile.json"
                      }
                      """;
        StopCommandResult? result = JsonSerializer.Deserialize<StopCommandResult>(json, this.options);
        Assert.NotNull(result);
        StopCommandResult copy = result with { };
        Assert.Equal(result, copy);
    }

    [Fact]
    public void TestDeserializingWithMissingPathThrows()
    {
        string json = "{}";
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<StopCommandResult>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithInvalidPathTypeThrows()
    {
        string json = """
                      {
                        "path": {}
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<StopCommandResult>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullPath()
    {
        string json = """
                      {
                        "path": null
                      }
                      """;
        StopCommandResult? result = JsonSerializer.Deserialize<StopCommandResult>(json, this.options);
        Assert.NotNull(result);
        Assert.Null(result.ProfilePath);
    }
}
