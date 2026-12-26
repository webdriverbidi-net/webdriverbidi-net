namespace WebDriverBiDi.Chromium.BrowsingContext;

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

public class AccessibilityNodeTests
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
                        "accessibilityId": "1",
                        "children": [{ "accessibilityId": "2", "children": [] }],
                        "role": "heading",
                        "name": "My heading",
                        "properties": { "level": "1" },
                        "sharedId": "mySharedId"
                      }
                      """;
        AccessibilityNode? node = JsonSerializer.Deserialize<AccessibilityNode>(json, this.options);
        Assert.NotNull(node);
        Assert.Equal("1", node.AccessibilityId);
        Assert.Equal("2", Assert.Single(node.Children).AccessibilityId);
        Assert.Equal("heading", node.Role);
        Assert.Equal("My heading", node.Name);
        Assert.NotNull(node.Properties);
        Assert.Equal(new KeyValuePair<string, string>("level", "1"), Assert.Single(node.Properties));
        Assert.Equal("mySharedId", node.SharedId);
    }

    [Fact]
    public void TestCopySemantics()
    {
        string json = """
                      {
                        "accessibilityId": "1",
                        "children": [{ "accessibilityId": "2", "children": [] }],
                        "role": "heading",
                        "name": "My heading",
                        "properties": { "level": "1" },
                        "sharedId": "mySharedId"
                      }
                      """;
        AccessibilityNode? node = JsonSerializer.Deserialize<AccessibilityNode>(json, this.options);
        Assert.NotNull(node);
        AccessibilityNode copy = node with { };
        Assert.Equal(node, copy);
    }

    [Fact]
    public void TestDeserializingWithMissingAccessibilityIdThrows()
    {
        string json = """
                      {
                        "children": [{ "accessibilityId": "2", "children": [] }],
                        "role": "heading",
                        "name": "My heading",
                        "properties": { "level": "1" },
                        "sharedId": "mySharedId"
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<AccessibilityNode>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithInvalidAccessibilityIdTypeThrows()
    {
        string json = """
                      {
                        "accessibilityId": {},
                        "children": [{ "accessibilityId": "2", "children": [] }],
                        "role": "heading",
                        "name": "My heading",
                        "properties": { "level": "1" },
                        "sharedId": "mySharedId"
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<AccessibilityNode>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullAccessibilityIdThrows()
    {
        string json = """
                      {
                        "accessibilityId": null,
                        "children": [{ "accessibilityId": "2", "children": [] }],
                        "role": "heading",
                        "name": "My heading",
                        "properties": { "level": "1" },
                        "sharedId": "mySharedId"
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<AccessibilityNode>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithMissingChildrenThrows()
    {
        string json = """
                      {
                        "accessibilityId": "1",
                        "role": "heading",
                        "name": "My heading",
                        "properties": { "level": "1" },
                        "sharedId": "mySharedId"
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<AccessibilityNode>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithInvalidChildrenTypeThrows()
    {
        string json = """
                      {
                        "accessibilityId": "1",
                        "children": "invalid",
                        "role": "heading",
                        "name": "My heading",
                        "properties": { "level": "1" },
                        "sharedId": "mySharedId"
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<AccessibilityNode>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullChildrenElementThrows()
    {
        string json = """
                      {
                        "accessibilityId": "1",
                        "children": [null],
                        "role": "heading",
                        "name": "My heading",
                        "properties": { "level": "1" },
                        "sharedId": "mySharedId"
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<AccessibilityNode>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullChildrenThrows()
    {
        string json = """
                      {
                        "accessibilityId": "1",
                        "children": null,
                        "role": "heading",
                        "name": "My heading",
                        "properties": { "level": "1" },
                        "sharedId": "mySharedId"
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<AccessibilityNode>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithMissingRole()
    {
        string json = """
                      {
                        "accessibilityId": "1",
                        "children": [{ "accessibilityId": "2", "children": [] }],
                        "name": "My heading",
                        "properties": { "level": "1" },
                        "sharedId": "mySharedId"
                      }
                      """;
        AccessibilityNode? node = JsonSerializer.Deserialize<AccessibilityNode>(json, this.options);
        Assert.NotNull(node);
        Assert.Null(node.Role);
    }

    [Fact]
    public void TestDeserializingWithInvalidRoleTypeThrows()
    {
        string json = """
                      {
                        "accessibilityId": "1",
                        "children": [{ "accessibilityId": "2", "children": [] }],
                        "role": {},
                        "name": "My heading",
                        "properties": { "level": "1" },
                        "sharedId": "mySharedId"
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<AccessibilityNode>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullRole()
    {
        string json = """
                      {
                        "accessibilityId": "1",
                        "children": [{ "accessibilityId": "2", "children": [] }],
                        "role": null,
                        "name": "My heading",
                        "properties": { "level": "1" },
                        "sharedId": "mySharedId"
                      }
                      """;
        AccessibilityNode? node = JsonSerializer.Deserialize<AccessibilityNode>(json, this.options);
        Assert.NotNull(node);
        Assert.Null(node.Role);
    }

    [Fact]
    public void TestDeserializingWithMissingName()
    {
        string json = """
                      {
                        "accessibilityId": "1",
                        "children": [{ "accessibilityId": "2", "children": [] }],
                        "role": "heading",
                        "properties": { "level": "1" },
                        "sharedId": "mySharedId"
                      }
                      """;
        AccessibilityNode? node = JsonSerializer.Deserialize<AccessibilityNode>(json, this.options);
        Assert.NotNull(node);
        Assert.Null(node.Name);
    }

    [Fact]
    public void TestDeserializingWithInvalidNameTypeThrows()
    {
        string json = """
                      {
                        "accessibilityId": "1",
                        "children": [{ "accessibilityId": "2", "children": [] }],
                        "role": "heading",
                        "name": {},
                        "properties": { "level": "1" },
                        "sharedId": "mySharedId"
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<AccessibilityNode>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullName()
    {
        string json = """
                      {
                        "accessibilityId": "1",
                        "children": [{ "accessibilityId": "2", "children": [] }],
                        "role": "heading",
                        "name": null,
                        "properties": { "level": "1" },
                        "sharedId": "mySharedId"
                      }
                      """;
        AccessibilityNode? node = JsonSerializer.Deserialize<AccessibilityNode>(json, this.options);
        Assert.NotNull(node);
        Assert.Null(node.Name);
    }

    [Fact]
    public void TestDeserializingWithMissingProperties()
    {
        string json = """
                      {
                        "accessibilityId": "1",
                        "children": [{ "accessibilityId": "2", "children": [] }],
                        "role": "heading",
                        "name": "My heading",
                        "sharedId": "mySharedId"
                      }
                      """;
        AccessibilityNode? node = JsonSerializer.Deserialize<AccessibilityNode>(json, this.options);
        Assert.NotNull(node);
        Assert.Null(node.Properties);
    }

    [Fact]
    public void TestDeserializingWithInvalidPropertiesTypeThrows()
    {
        string json = """
                      {
                        "accessibilityId": "1",
                        "children": [{ "accessibilityId": "2", "children": [] }],
                        "role": "heading",
                        "name": "My heading",
                        "properties": "invalid",
                        "sharedId": "mySharedId"
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<AccessibilityNode>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullProperties()
    {
        string json = """
                      {
                        "accessibilityId": "1",
                        "children": [{ "accessibilityId": "2", "children": [] }],
                        "role": "heading",
                        "name": "My heading",
                        "properties": null,
                        "sharedId": "mySharedId"
                      }
                      """;
        AccessibilityNode? node = JsonSerializer.Deserialize<AccessibilityNode>(json, this.options);
        Assert.NotNull(node);
        Assert.Null(node.Properties);
    }

    [Fact]
    public void TestDeserializingWithMissingSharedId()
    {
        string json = """
                      {
                        "accessibilityId": "1",
                        "children": [{ "accessibilityId": "2", "children": [] }],
                        "role": "heading",
                        "name": "My heading",
                        "properties": { "level": "1" }
                      }
                      """;
        AccessibilityNode? node = JsonSerializer.Deserialize<AccessibilityNode>(json, this.options);
        Assert.NotNull(node);
        Assert.Null(node.SharedId);
    }

    [Fact]
    public void TestDeserializingWithInvalidSharedIdTypeThrows()
    {
        string json = """
                      {
                        "accessibilityId": "1",
                        "children": [{ "accessibilityId": "2", "children": [] }],
                        "role": "heading",
                        "name": "My heading",
                        "properties": { "level": "1" },
                        "sharedId": {}
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<AccessibilityNode>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullSharedId()
    {
        string json = """
                      {
                        "accessibilityId": "1",
                        "children": [{ "accessibilityId": "2", "children": [] }],
                        "role": "heading",
                        "name": "My heading",
                        "properties": { "level": "1" },
                        "sharedId": null
                      }
                      """;
        AccessibilityNode? node = JsonSerializer.Deserialize<AccessibilityNode>(json, this.options);
        Assert.NotNull(node);
        Assert.Null(node.SharedId);
    }

    [Fact]
    public void TestDeserializingWithNullPropertyValueThrows()
    {
        string json = """
                      {
                        "accessibilityId": "1",
                        "children": [],
                        "properties": { "level": null }
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<AccessibilityNode>(json, this.options));
    }
}
