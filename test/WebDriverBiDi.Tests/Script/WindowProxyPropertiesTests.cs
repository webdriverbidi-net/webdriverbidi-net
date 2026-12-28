namespace WebDriverBiDi.Script;

using System.Text.Json;

public class WindowProxyPropertiesTests
{
    [Fact]
    public void TestCanDeserialize()
    {
        string json = """
                      {
                        "context": "myContextId"
                      }
                      """;
        WindowProxyProperties? windowProxyProperties = JsonSerializer.Deserialize<WindowProxyProperties>(json);
        Assert.NotNull(windowProxyProperties);
        Assert.Equal("myContextId", windowProxyProperties.BrowsingContextId);
    }

    [Fact]
    public void TestCopySemantics()
    {
        string json = """
                      {
                        "context": "myContextId"
                      }
                      """;
        WindowProxyProperties? windowProxyProperties = JsonSerializer.Deserialize<WindowProxyProperties>(json);
        Assert.NotNull(windowProxyProperties);
        WindowProxyProperties copy = windowProxyProperties with { };
        Assert.Equal(windowProxyProperties, copy);
    }

    [Fact]
    public void TestDeserializeWithInvalidContextTypeThrows()
    {
        string json = """
                      {
                        "context": {}
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<WindowProxyProperties>(json));
    }

    [Fact]
    public void TestDeserializeWithMissingContextThrows()
    {
        string json = """
                      {
                        "nodeType": 1
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<WindowProxyProperties>(json));
    }
}
