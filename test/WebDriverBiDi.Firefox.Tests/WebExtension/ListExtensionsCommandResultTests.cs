namespace WebDriverBiDi.Firefox.WebExtension;

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

public class ListExtensionsCommandResultTests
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
                        "extensions": [{ "id": "myId", "name": "My Extension", "version": "1.0", "manifestVersion": 3, "isActive": true, "isSystem": false, "hidden": true, "temporarilyInstalled": true }]
                      }
                      """;
        ListExtensionsCommandResult? result = JsonSerializer.Deserialize<ListExtensionsCommandResult>(json, this.options);
        Assert.NotNull(result);
        Assert.Equal("myId", Assert.Single(result.Extensions).ExtensionId);
    }

    [Fact]
    public void TestDeserializingWithMissingExtensionsThrows()
    {
        string json = "{}";
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ListExtensionsCommandResult>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullExtensionsElementThrows()
    {
        string json = """
                      {
                        "extensions": [null]
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ListExtensionsCommandResult>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullExtensionsThrows()
    {
        string json = """
                      {
                        "extensions": null
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ListExtensionsCommandResult>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithInvalidExtensionsTypeThrows()
    {
        string json = """
                      {
                        "extensions": "invalid"
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ListExtensionsCommandResult>(json, this.options));
    }

    [Fact]
    public void TestCopySemantics()
    {
        string json = """
                      {
                        "extensions": [{ "id": "myId", "name": "My Extension", "version": "1.0", "manifestVersion": 3, "isActive": true, "isSystem": false, "hidden": true, "temporarilyInstalled": true }]
                      }
                      """;
        ListExtensionsCommandResult? result = JsonSerializer.Deserialize<ListExtensionsCommandResult>(json, this.options);
        Assert.NotNull(result);
        ListExtensionsCommandResult copy = result with { };
        Assert.Equal(result, copy);
    }
}
