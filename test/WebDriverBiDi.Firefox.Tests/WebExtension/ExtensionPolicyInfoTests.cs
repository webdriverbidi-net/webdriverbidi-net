namespace WebDriverBiDi.Firefox.WebExtension;

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

public class ExtensionPolicyInfoTests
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
                        "uuid": "myUuid",
                        "baseURL": "moz-extension://myUuid/",
                        "extensionURL": "moz-extension://myUuid/page",
                        "backgroundScripts": ["background.js"]
                      }
                      """;
        ExtensionPolicyInfo? policy = JsonSerializer.Deserialize<ExtensionPolicyInfo>(json, this.options);
        Assert.NotNull(policy);
        Assert.Equal("myUuid", policy.Uuid);
        Assert.Equal("moz-extension://myUuid/", policy.BaseUrl);
        Assert.Equal("moz-extension://myUuid/page", policy.ExtensionUrl);
        Assert.Equal("background.js", Assert.Single(policy.BackgroundScripts));
    }

    [Fact]
    public void TestCopySemantics()
    {
        string json = """
                      {
                        "uuid": "myUuid",
                        "baseURL": "moz-extension://myUuid/",
                        "extensionURL": "moz-extension://myUuid/page",
                        "backgroundScripts": ["background.js"]
                      }
                      """;
        ExtensionPolicyInfo? policy = JsonSerializer.Deserialize<ExtensionPolicyInfo>(json, this.options);
        Assert.NotNull(policy);
        ExtensionPolicyInfo copy = policy with { };
        Assert.Equal(policy, copy);
    }

    [Fact]
    public void TestDeserializingWithMissingUuidThrows()
    {
        string json = """
                      {
                        "baseURL": "moz-extension://myUuid/",
                        "extensionURL": "moz-extension://myUuid/page",
                        "backgroundScripts": ["background.js"]
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ExtensionPolicyInfo>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithInvalidUuidTypeThrows()
    {
        string json = """
                      {
                        "uuid": {},
                        "baseURL": "moz-extension://myUuid/",
                        "extensionURL": "moz-extension://myUuid/page",
                        "backgroundScripts": ["background.js"]
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ExtensionPolicyInfo>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullUuidThrows()
    {
        string json = """
                      {
                        "uuid": null,
                        "baseURL": "moz-extension://myUuid/",
                        "extensionURL": "moz-extension://myUuid/page",
                        "backgroundScripts": ["background.js"]
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ExtensionPolicyInfo>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithMissingBaseURLThrows()
    {
        string json = """
                      {
                        "uuid": "myUuid",
                        "extensionURL": "moz-extension://myUuid/page",
                        "backgroundScripts": ["background.js"]
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ExtensionPolicyInfo>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithInvalidBaseURLTypeThrows()
    {
        string json = """
                      {
                        "uuid": "myUuid",
                        "baseURL": {},
                        "extensionURL": "moz-extension://myUuid/page",
                        "backgroundScripts": ["background.js"]
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ExtensionPolicyInfo>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullBaseURLThrows()
    {
        string json = """
                      {
                        "uuid": "myUuid",
                        "baseURL": null,
                        "extensionURL": "moz-extension://myUuid/page",
                        "backgroundScripts": ["background.js"]
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ExtensionPolicyInfo>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithMissingExtensionURLThrows()
    {
        string json = """
                      {
                        "uuid": "myUuid",
                        "baseURL": "moz-extension://myUuid/",
                        "backgroundScripts": ["background.js"]
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ExtensionPolicyInfo>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithInvalidExtensionURLTypeThrows()
    {
        string json = """
                      {
                        "uuid": "myUuid",
                        "baseURL": "moz-extension://myUuid/",
                        "extensionURL": {},
                        "backgroundScripts": ["background.js"]
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ExtensionPolicyInfo>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullExtensionURLThrows()
    {
        string json = """
                      {
                        "uuid": "myUuid",
                        "baseURL": "moz-extension://myUuid/",
                        "extensionURL": null,
                        "backgroundScripts": ["background.js"]
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ExtensionPolicyInfo>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithMissingBackgroundScriptsThrows()
    {
        string json = """
                      {
                        "uuid": "myUuid",
                        "baseURL": "moz-extension://myUuid/",
                        "extensionURL": "moz-extension://myUuid/page"
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ExtensionPolicyInfo>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithInvalidBackgroundScriptsTypeThrows()
    {
        string json = """
                      {
                        "uuid": "myUuid",
                        "baseURL": "moz-extension://myUuid/",
                        "extensionURL": "moz-extension://myUuid/page",
                        "backgroundScripts": "invalid"
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ExtensionPolicyInfo>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullBackgroundScriptsElementThrows()
    {
        string json = """
                      {
                        "uuid": "myUuid",
                        "baseURL": "moz-extension://myUuid/",
                        "extensionURL": "moz-extension://myUuid/page",
                        "backgroundScripts": [null]
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ExtensionPolicyInfo>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullBackgroundScriptsThrows()
    {
        string json = """
                      {
                        "uuid": "myUuid",
                        "baseURL": "moz-extension://myUuid/",
                        "extensionURL": "moz-extension://myUuid/page",
                        "backgroundScripts": null
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ExtensionPolicyInfo>(json, this.options));
    }
}
