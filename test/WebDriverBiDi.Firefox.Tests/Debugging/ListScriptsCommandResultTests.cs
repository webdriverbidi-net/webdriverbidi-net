namespace WebDriverBiDi.Firefox.Debugging;

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

public class ListScriptsCommandResultTests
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
                        "scripts": ["https://example.com/script.js"]
                      }
                      """;
        ListScriptsCommandResult? result = JsonSerializer.Deserialize<ListScriptsCommandResult>(json, this.options);
        Assert.NotNull(result);
        Assert.Equal("https://example.com/script.js", Assert.Single(result.ScriptUrls));
    }

    [Fact]
    public void TestCopySemantics()
    {
        string json = """
                      {
                        "scripts": ["https://example.com/script.js"]
                      }
                      """;
        ListScriptsCommandResult? result = JsonSerializer.Deserialize<ListScriptsCommandResult>(json, this.options);
        Assert.NotNull(result);
        ListScriptsCommandResult copy = result with { };
        Assert.Equal(result, copy);
    }

    [Fact]
    public void TestDeserializingWithMissingScriptsThrows()
    {
        string json = "{}";
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ListScriptsCommandResult>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithInvalidScriptsTypeThrows()
    {
        string json = """
                      {
                        "scripts": "invalid"
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ListScriptsCommandResult>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullScriptsElementThrows()
    {
        string json = """
                      {
                        "scripts": [null]
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ListScriptsCommandResult>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullScriptsThrows()
    {
        string json = """
                      {
                        "scripts": null
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ListScriptsCommandResult>(json, this.options));
    }
}
