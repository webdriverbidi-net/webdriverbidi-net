namespace WebDriverBiDi.Firefox.WebExtension;

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

public class ExtensionInfoTests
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
                        "id": "myId",
                        "name": "My Extension",
                        "version": "1.0",
                        "manifestVersion": 3,
                        "isActive": true,
                        "isSystem": false,
                        "hidden": true,
                        "temporarilyInstalled": true,
                        "sourceURL": "file:///extension",
                        "policy": { "uuid": "myUuid", "baseURL": "moz-extension://myUuid/", "extensionURL": "moz-extension://myUuid/page", "backgroundScripts": ["background.js"] }
                      }
                      """;
        ExtensionInfo? extension = JsonSerializer.Deserialize<ExtensionInfo>(json, this.options);
        Assert.NotNull(extension);
        Assert.Equal("myId", extension.ExtensionId);
        Assert.Equal("My Extension", extension.Name);
        Assert.Equal("1.0", extension.Version);
        Assert.Equal(3UL, extension.ManifestVersion);
        Assert.True(extension.IsActive);
        Assert.False(extension.IsSystem);
        Assert.True(extension.IsHidden);
        Assert.True(extension.IsTemporarilyInstalled);
        Assert.Equal("file:///extension", extension.SourceUrl);
        Assert.Equal("myUuid", extension.Policy?.Uuid);
    }

    [Fact]
    public void TestCopySemantics()
    {
        string json = """
                      {
                        "id": "myId",
                        "name": "My Extension",
                        "version": "1.0",
                        "manifestVersion": 3,
                        "isActive": true,
                        "isSystem": false,
                        "hidden": true,
                        "temporarilyInstalled": true,
                        "sourceURL": "file:///extension",
                        "policy": { "uuid": "myUuid", "baseURL": "moz-extension://myUuid/", "extensionURL": "moz-extension://myUuid/page", "backgroundScripts": ["background.js"] }
                      }
                      """;
        ExtensionInfo? extension = JsonSerializer.Deserialize<ExtensionInfo>(json, this.options);
        Assert.NotNull(extension);
        ExtensionInfo copy = extension with { };
        Assert.Equal(extension, copy);
    }

    [Fact]
    public void TestDeserializingWithMissingIdThrows()
    {
        string json = """
                      {
                        "name": "My Extension",
                        "version": "1.0",
                        "manifestVersion": 3,
                        "isActive": true,
                        "isSystem": false,
                        "hidden": true,
                        "temporarilyInstalled": true,
                        "sourceURL": "file:///extension",
                        "policy": { "uuid": "myUuid", "baseURL": "moz-extension://myUuid/", "extensionURL": "moz-extension://myUuid/page", "backgroundScripts": ["background.js"] }
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ExtensionInfo>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithInvalidIdTypeThrows()
    {
        string json = """
                      {
                        "id": {},
                        "name": "My Extension",
                        "version": "1.0",
                        "manifestVersion": 3,
                        "isActive": true,
                        "isSystem": false,
                        "hidden": true,
                        "temporarilyInstalled": true,
                        "sourceURL": "file:///extension",
                        "policy": { "uuid": "myUuid", "baseURL": "moz-extension://myUuid/", "extensionURL": "moz-extension://myUuid/page", "backgroundScripts": ["background.js"] }
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ExtensionInfo>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullIdThrows()
    {
        string json = """
                      {
                        "id": null,
                        "name": "My Extension",
                        "version": "1.0",
                        "manifestVersion": 3,
                        "isActive": true,
                        "isSystem": false,
                        "hidden": true,
                        "temporarilyInstalled": true,
                        "sourceURL": "file:///extension",
                        "policy": { "uuid": "myUuid", "baseURL": "moz-extension://myUuid/", "extensionURL": "moz-extension://myUuid/page", "backgroundScripts": ["background.js"] }
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ExtensionInfo>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithMissingNameThrows()
    {
        string json = """
                      {
                        "id": "myId",
                        "version": "1.0",
                        "manifestVersion": 3,
                        "isActive": true,
                        "isSystem": false,
                        "hidden": true,
                        "temporarilyInstalled": true,
                        "sourceURL": "file:///extension",
                        "policy": { "uuid": "myUuid", "baseURL": "moz-extension://myUuid/", "extensionURL": "moz-extension://myUuid/page", "backgroundScripts": ["background.js"] }
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ExtensionInfo>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithInvalidNameTypeThrows()
    {
        string json = """
                      {
                        "id": "myId",
                        "name": {},
                        "version": "1.0",
                        "manifestVersion": 3,
                        "isActive": true,
                        "isSystem": false,
                        "hidden": true,
                        "temporarilyInstalled": true,
                        "sourceURL": "file:///extension",
                        "policy": { "uuid": "myUuid", "baseURL": "moz-extension://myUuid/", "extensionURL": "moz-extension://myUuid/page", "backgroundScripts": ["background.js"] }
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ExtensionInfo>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullNameThrows()
    {
        string json = """
                      {
                        "id": "myId",
                        "name": null,
                        "version": "1.0",
                        "manifestVersion": 3,
                        "isActive": true,
                        "isSystem": false,
                        "hidden": true,
                        "temporarilyInstalled": true,
                        "sourceURL": "file:///extension",
                        "policy": { "uuid": "myUuid", "baseURL": "moz-extension://myUuid/", "extensionURL": "moz-extension://myUuid/page", "backgroundScripts": ["background.js"] }
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ExtensionInfo>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithMissingVersionThrows()
    {
        string json = """
                      {
                        "id": "myId",
                        "name": "My Extension",
                        "manifestVersion": 3,
                        "isActive": true,
                        "isSystem": false,
                        "hidden": true,
                        "temporarilyInstalled": true,
                        "sourceURL": "file:///extension",
                        "policy": { "uuid": "myUuid", "baseURL": "moz-extension://myUuid/", "extensionURL": "moz-extension://myUuid/page", "backgroundScripts": ["background.js"] }
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ExtensionInfo>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithInvalidVersionTypeThrows()
    {
        string json = """
                      {
                        "id": "myId",
                        "name": "My Extension",
                        "version": {},
                        "manifestVersion": 3,
                        "isActive": true,
                        "isSystem": false,
                        "hidden": true,
                        "temporarilyInstalled": true,
                        "sourceURL": "file:///extension",
                        "policy": { "uuid": "myUuid", "baseURL": "moz-extension://myUuid/", "extensionURL": "moz-extension://myUuid/page", "backgroundScripts": ["background.js"] }
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ExtensionInfo>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullVersionThrows()
    {
        string json = """
                      {
                        "id": "myId",
                        "name": "My Extension",
                        "version": null,
                        "manifestVersion": 3,
                        "isActive": true,
                        "isSystem": false,
                        "hidden": true,
                        "temporarilyInstalled": true,
                        "sourceURL": "file:///extension",
                        "policy": { "uuid": "myUuid", "baseURL": "moz-extension://myUuid/", "extensionURL": "moz-extension://myUuid/page", "backgroundScripts": ["background.js"] }
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ExtensionInfo>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithMissingManifestVersionThrows()
    {
        string json = """
                      {
                        "id": "myId",
                        "name": "My Extension",
                        "version": "1.0",
                        "isActive": true,
                        "isSystem": false,
                        "hidden": true,
                        "temporarilyInstalled": true,
                        "sourceURL": "file:///extension",
                        "policy": { "uuid": "myUuid", "baseURL": "moz-extension://myUuid/", "extensionURL": "moz-extension://myUuid/page", "backgroundScripts": ["background.js"] }
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ExtensionInfo>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithInvalidManifestVersionTypeThrows()
    {
        string json = """
                      {
                        "id": "myId",
                        "name": "My Extension",
                        "version": "1.0",
                        "manifestVersion": "invalid",
                        "isActive": true,
                        "isSystem": false,
                        "hidden": true,
                        "temporarilyInstalled": true,
                        "sourceURL": "file:///extension",
                        "policy": { "uuid": "myUuid", "baseURL": "moz-extension://myUuid/", "extensionURL": "moz-extension://myUuid/page", "backgroundScripts": ["background.js"] }
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ExtensionInfo>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullManifestVersionThrows()
    {
        string json = """
                      {
                        "id": "myId",
                        "name": "My Extension",
                        "version": "1.0",
                        "manifestVersion": null,
                        "isActive": true,
                        "isSystem": false,
                        "hidden": true,
                        "temporarilyInstalled": true,
                        "sourceURL": "file:///extension",
                        "policy": { "uuid": "myUuid", "baseURL": "moz-extension://myUuid/", "extensionURL": "moz-extension://myUuid/page", "backgroundScripts": ["background.js"] }
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ExtensionInfo>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithMissingIsActiveThrows()
    {
        string json = """
                      {
                        "id": "myId",
                        "name": "My Extension",
                        "version": "1.0",
                        "manifestVersion": 3,
                        "isSystem": false,
                        "hidden": true,
                        "temporarilyInstalled": true,
                        "sourceURL": "file:///extension",
                        "policy": { "uuid": "myUuid", "baseURL": "moz-extension://myUuid/", "extensionURL": "moz-extension://myUuid/page", "backgroundScripts": ["background.js"] }
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ExtensionInfo>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithInvalidIsActiveTypeThrows()
    {
        string json = """
                      {
                        "id": "myId",
                        "name": "My Extension",
                        "version": "1.0",
                        "manifestVersion": 3,
                        "isActive": "invalid",
                        "isSystem": false,
                        "hidden": true,
                        "temporarilyInstalled": true,
                        "sourceURL": "file:///extension",
                        "policy": { "uuid": "myUuid", "baseURL": "moz-extension://myUuid/", "extensionURL": "moz-extension://myUuid/page", "backgroundScripts": ["background.js"] }
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ExtensionInfo>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullIsActiveThrows()
    {
        string json = """
                      {
                        "id": "myId",
                        "name": "My Extension",
                        "version": "1.0",
                        "manifestVersion": 3,
                        "isActive": null,
                        "isSystem": false,
                        "hidden": true,
                        "temporarilyInstalled": true,
                        "sourceURL": "file:///extension",
                        "policy": { "uuid": "myUuid", "baseURL": "moz-extension://myUuid/", "extensionURL": "moz-extension://myUuid/page", "backgroundScripts": ["background.js"] }
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ExtensionInfo>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithMissingIsSystemThrows()
    {
        string json = """
                      {
                        "id": "myId",
                        "name": "My Extension",
                        "version": "1.0",
                        "manifestVersion": 3,
                        "isActive": true,
                        "hidden": true,
                        "temporarilyInstalled": true,
                        "sourceURL": "file:///extension",
                        "policy": { "uuid": "myUuid", "baseURL": "moz-extension://myUuid/", "extensionURL": "moz-extension://myUuid/page", "backgroundScripts": ["background.js"] }
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ExtensionInfo>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithInvalidIsSystemTypeThrows()
    {
        string json = """
                      {
                        "id": "myId",
                        "name": "My Extension",
                        "version": "1.0",
                        "manifestVersion": 3,
                        "isActive": true,
                        "isSystem": "invalid",
                        "hidden": true,
                        "temporarilyInstalled": true,
                        "sourceURL": "file:///extension",
                        "policy": { "uuid": "myUuid", "baseURL": "moz-extension://myUuid/", "extensionURL": "moz-extension://myUuid/page", "backgroundScripts": ["background.js"] }
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ExtensionInfo>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullIsSystemThrows()
    {
        string json = """
                      {
                        "id": "myId",
                        "name": "My Extension",
                        "version": "1.0",
                        "manifestVersion": 3,
                        "isActive": true,
                        "isSystem": null,
                        "hidden": true,
                        "temporarilyInstalled": true,
                        "sourceURL": "file:///extension",
                        "policy": { "uuid": "myUuid", "baseURL": "moz-extension://myUuid/", "extensionURL": "moz-extension://myUuid/page", "backgroundScripts": ["background.js"] }
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ExtensionInfo>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithMissingHiddenThrows()
    {
        string json = """
                      {
                        "id": "myId",
                        "name": "My Extension",
                        "version": "1.0",
                        "manifestVersion": 3,
                        "isActive": true,
                        "isSystem": false,
                        "temporarilyInstalled": true,
                        "sourceURL": "file:///extension",
                        "policy": { "uuid": "myUuid", "baseURL": "moz-extension://myUuid/", "extensionURL": "moz-extension://myUuid/page", "backgroundScripts": ["background.js"] }
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ExtensionInfo>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithInvalidHiddenTypeThrows()
    {
        string json = """
                      {
                        "id": "myId",
                        "name": "My Extension",
                        "version": "1.0",
                        "manifestVersion": 3,
                        "isActive": true,
                        "isSystem": false,
                        "hidden": "invalid",
                        "temporarilyInstalled": true,
                        "sourceURL": "file:///extension",
                        "policy": { "uuid": "myUuid", "baseURL": "moz-extension://myUuid/", "extensionURL": "moz-extension://myUuid/page", "backgroundScripts": ["background.js"] }
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ExtensionInfo>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullHiddenThrows()
    {
        string json = """
                      {
                        "id": "myId",
                        "name": "My Extension",
                        "version": "1.0",
                        "manifestVersion": 3,
                        "isActive": true,
                        "isSystem": false,
                        "hidden": null,
                        "temporarilyInstalled": true,
                        "sourceURL": "file:///extension",
                        "policy": { "uuid": "myUuid", "baseURL": "moz-extension://myUuid/", "extensionURL": "moz-extension://myUuid/page", "backgroundScripts": ["background.js"] }
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ExtensionInfo>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithMissingTemporarilyInstalledThrows()
    {
        string json = """
                      {
                        "id": "myId",
                        "name": "My Extension",
                        "version": "1.0",
                        "manifestVersion": 3,
                        "isActive": true,
                        "isSystem": false,
                        "hidden": true,
                        "sourceURL": "file:///extension",
                        "policy": { "uuid": "myUuid", "baseURL": "moz-extension://myUuid/", "extensionURL": "moz-extension://myUuid/page", "backgroundScripts": ["background.js"] }
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ExtensionInfo>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithInvalidTemporarilyInstalledTypeThrows()
    {
        string json = """
                      {
                        "id": "myId",
                        "name": "My Extension",
                        "version": "1.0",
                        "manifestVersion": 3,
                        "isActive": true,
                        "isSystem": false,
                        "hidden": true,
                        "temporarilyInstalled": "invalid",
                        "sourceURL": "file:///extension",
                        "policy": { "uuid": "myUuid", "baseURL": "moz-extension://myUuid/", "extensionURL": "moz-extension://myUuid/page", "backgroundScripts": ["background.js"] }
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ExtensionInfo>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullTemporarilyInstalledThrows()
    {
        string json = """
                      {
                        "id": "myId",
                        "name": "My Extension",
                        "version": "1.0",
                        "manifestVersion": 3,
                        "isActive": true,
                        "isSystem": false,
                        "hidden": true,
                        "temporarilyInstalled": null,
                        "sourceURL": "file:///extension",
                        "policy": { "uuid": "myUuid", "baseURL": "moz-extension://myUuid/", "extensionURL": "moz-extension://myUuid/page", "backgroundScripts": ["background.js"] }
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ExtensionInfo>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithMissingSourceURL()
    {
        string json = """
                      {
                        "id": "myId",
                        "name": "My Extension",
                        "version": "1.0",
                        "manifestVersion": 3,
                        "isActive": true,
                        "isSystem": false,
                        "hidden": true,
                        "temporarilyInstalled": true,
                        "policy": { "uuid": "myUuid", "baseURL": "moz-extension://myUuid/", "extensionURL": "moz-extension://myUuid/page", "backgroundScripts": ["background.js"] }
                      }
                      """;
        ExtensionInfo? extension = JsonSerializer.Deserialize<ExtensionInfo>(json, this.options);
        Assert.NotNull(extension);
        Assert.Null(extension.SourceUrl);
    }

    [Fact]
    public void TestDeserializingWithInvalidSourceURLTypeThrows()
    {
        string json = """
                      {
                        "id": "myId",
                        "name": "My Extension",
                        "version": "1.0",
                        "manifestVersion": 3,
                        "isActive": true,
                        "isSystem": false,
                        "hidden": true,
                        "temporarilyInstalled": true,
                        "sourceURL": {},
                        "policy": { "uuid": "myUuid", "baseURL": "moz-extension://myUuid/", "extensionURL": "moz-extension://myUuid/page", "backgroundScripts": ["background.js"] }
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ExtensionInfo>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullSourceURL()
    {
        string json = """
                      {
                        "id": "myId",
                        "name": "My Extension",
                        "version": "1.0",
                        "manifestVersion": 3,
                        "isActive": true,
                        "isSystem": false,
                        "hidden": true,
                        "temporarilyInstalled": true,
                        "sourceURL": null,
                        "policy": { "uuid": "myUuid", "baseURL": "moz-extension://myUuid/", "extensionURL": "moz-extension://myUuid/page", "backgroundScripts": ["background.js"] }
                      }
                      """;
        ExtensionInfo? extension = JsonSerializer.Deserialize<ExtensionInfo>(json, this.options);
        Assert.NotNull(extension);
        Assert.Null(extension.SourceUrl);
    }

    [Fact]
    public void TestDeserializingWithMissingPolicy()
    {
        string json = """
                      {
                        "id": "myId",
                        "name": "My Extension",
                        "version": "1.0",
                        "manifestVersion": 3,
                        "isActive": true,
                        "isSystem": false,
                        "hidden": true,
                        "temporarilyInstalled": true,
                        "sourceURL": "file:///extension"
                      }
                      """;
        ExtensionInfo? extension = JsonSerializer.Deserialize<ExtensionInfo>(json, this.options);
        Assert.NotNull(extension);
        Assert.Null(extension.Policy);
    }

    [Fact]
    public void TestDeserializingWithInvalidPolicyTypeThrows()
    {
        string json = """
                      {
                        "id": "myId",
                        "name": "My Extension",
                        "version": "1.0",
                        "manifestVersion": 3,
                        "isActive": true,
                        "isSystem": false,
                        "hidden": true,
                        "temporarilyInstalled": true,
                        "sourceURL": "file:///extension",
                        "policy": "invalid"
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ExtensionInfo>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullPolicy()
    {
        string json = """
                      {
                        "id": "myId",
                        "name": "My Extension",
                        "version": "1.0",
                        "manifestVersion": 3,
                        "isActive": true,
                        "isSystem": false,
                        "hidden": true,
                        "temporarilyInstalled": true,
                        "sourceURL": "file:///extension",
                        "policy": null
                      }
                      """;
        ExtensionInfo? extension = JsonSerializer.Deserialize<ExtensionInfo>(json, this.options);
        Assert.NotNull(extension);
        Assert.Null(extension.Policy);
    }
}
