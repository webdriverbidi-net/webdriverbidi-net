namespace WebDriverBiDi.Chromium.BrowsingContext;

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

public class GetAccessibilityTreeCommandResultTests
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
                        "root": { "accessibilityId": "2", "children": [] }
                      }
                      """;
        GetAccessibilityTreeCommandResult? result = JsonSerializer.Deserialize<GetAccessibilityTreeCommandResult>(json, this.options);
        Assert.NotNull(result);
        Assert.Equal("2", result.Root.AccessibilityId);
    }

    [Fact]
    public void TestDeserializingWithMissingRootThrows()
    {
        string json = "{}";
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<GetAccessibilityTreeCommandResult>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullRootThrows()
    {
        string json = """
                      {
                        "root": null
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<GetAccessibilityTreeCommandResult>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithInvalidRootTypeThrows()
    {
        string json = """
                      {
                        "root": "invalid"
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<GetAccessibilityTreeCommandResult>(json, this.options));
    }

    [Fact]
    public void TestCopySemantics()
    {
        string json = """
                      {
                        "root": { "accessibilityId": "2", "children": [] }
                      }
                      """;
        GetAccessibilityTreeCommandResult? result = JsonSerializer.Deserialize<GetAccessibilityTreeCommandResult>(json, this.options);
        Assert.NotNull(result);
        GetAccessibilityTreeCommandResult copy = result with { };
        Assert.Equal(result, copy);
    }
}
