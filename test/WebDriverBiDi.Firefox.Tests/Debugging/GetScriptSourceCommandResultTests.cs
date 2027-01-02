namespace WebDriverBiDi.Firefox.Debugging;

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

public class GetScriptSourceCommandResultTests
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
                        "source": "let value = 1;"
                      }
                      """;
        GetScriptSourceCommandResult? result = JsonSerializer.Deserialize<GetScriptSourceCommandResult>(json, this.options);
        Assert.NotNull(result);
        Assert.Equal("let value = 1;", result.Source);
    }

    [Fact]
    public void TestDeserializingWithMissingSourceThrows()
    {
        string json = "{}";
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<GetScriptSourceCommandResult>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullSourceThrows()
    {
        string json = """
                      {
                        "source": null
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<GetScriptSourceCommandResult>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithInvalidSourceTypeThrows()
    {
        string json = """
                      {
                        "source": {}
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<GetScriptSourceCommandResult>(json, this.options));
    }

    [Fact]
    public void TestCopySemantics()
    {
        string json = """
                      {
                        "source": "let value = 1;"
                      }
                      """;
        GetScriptSourceCommandResult? result = JsonSerializer.Deserialize<GetScriptSourceCommandResult>(json, this.options);
        Assert.NotNull(result);
        GetScriptSourceCommandResult copy = result with { };
        Assert.Equal(result, copy);
    }
}
