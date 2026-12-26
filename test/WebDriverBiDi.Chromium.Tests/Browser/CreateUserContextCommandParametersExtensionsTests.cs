namespace WebDriverBiDi.Chromium.Browser;

using WebDriverBiDi.Browser;

public class CreateUserContextCommandParametersExtensionsTests
{
    [Fact]
    public void TestCanSetProxyServer()
    {
        CreateUserContextCommandParameters target = new();
        Assert.Null(target.ProxyServer);

        target.ProxyServer = "http://localhost:8080";
        Assert.Equal("http://localhost:8080", target.ProxyServer);
        KeyValuePair<string, object?> entry = Assert.Single(target.AdditionalData);
        Assert.Equal("goog:proxyServer", entry.Key);
        Assert.Equal("http://localhost:8080", entry.Value);

        target.ProxyServer = null;
        Assert.Null(target.ProxyServer);
        Assert.Empty(target.AdditionalData);
    }

    [Fact]
    public void TestCanSetProxyBypassList()
    {
        CreateUserContextCommandParameters target = new();
        Assert.Null(target.ProxyBypassList);

        target.ProxyBypassList = ["localhost", "*.example.com"];
        Assert.Equal(["localhost", "*.example.com"], target.ProxyBypassList);
        KeyValuePair<string, object?> entry = Assert.Single(target.AdditionalData);
        Assert.Equal("goog:proxyBypassList", entry.Key);

        // Native AOT has metadata for this type of list.
        Assert.IsType<List<object?>>(entry.Value);

        target.ProxyBypassList = null;
        Assert.Null(target.ProxyBypassList);
        Assert.Empty(target.AdditionalData);
    }
}
