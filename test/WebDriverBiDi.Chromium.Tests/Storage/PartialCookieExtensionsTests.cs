namespace WebDriverBiDi.Chromium.Storage;

using WebDriverBiDi.Chromium.Network;
using WebDriverBiDi.Network;
using WebDriverBiDi.Storage;

public class PartialCookieExtensionsTests
{
    [Theory]
    [InlineData(CookiePriority.Low, "Low")]
    [InlineData(CookiePriority.Medium, "Medium")]
    [InlineData(CookiePriority.High, "High")]
    public void TestCanSetPriority(CookiePriority value, string expected)
    {
        PartialCookie target = new("myCookie", BytesValue.FromString("myValue"), "example.com");
        Assert.Null(target.Priority);

        target.Priority = value;
        Assert.Equal(value, target.Priority);
        KeyValuePair<string, object?> entry = Assert.Single(target.AdditionalData);
        Assert.Equal("goog:priority", entry.Key);
        Assert.Equal(expected, entry.Value);

        target.Priority = null;
        Assert.Null(target.Priority);
        Assert.Empty(target.AdditionalData);
    }

    [Fact]
    public void TestCanSetSourcePort()
    {
        PartialCookie target = new("myCookie", BytesValue.FromString("myValue"), "example.com");
        Assert.Null(target.SourcePort);

        target.SourcePort = 443L;
        Assert.Equal(443L, target.SourcePort);
        KeyValuePair<string, object?> entry = Assert.Single(target.AdditionalData);
        Assert.Equal("goog:sourcePort", entry.Key);
        Assert.Equal(443L, entry.Value);

        target.SourcePort = null;
        Assert.Null(target.SourcePort);
        Assert.Empty(target.AdditionalData);
    }

    [Theory]
    [InlineData(CookieSourceScheme.Unset, "Unset")]
    [InlineData(CookieSourceScheme.NonSecure, "NonSecure")]
    [InlineData(CookieSourceScheme.Secure, "Secure")]
    public void TestCanSetSourceScheme(CookieSourceScheme value, string expected)
    {
        PartialCookie target = new("myCookie", BytesValue.FromString("myValue"), "example.com");
        Assert.Null(target.SourceScheme);

        target.SourceScheme = value;
        Assert.Equal(value, target.SourceScheme);
        KeyValuePair<string, object?> entry = Assert.Single(target.AdditionalData);
        Assert.Equal("goog:sourceScheme", entry.Key);
        Assert.Equal(expected, entry.Value);

        target.SourceScheme = null;
        Assert.Null(target.SourceScheme);
        Assert.Empty(target.AdditionalData);
    }

    [Fact]
    public void TestCanSetUrl()
    {
        PartialCookie target = new("myCookie", BytesValue.FromString("myValue"), "example.com");
        Assert.Null(target.Url);

        target.Url = "https://example.com/path";
        Assert.Equal("https://example.com/path", target.Url);
        KeyValuePair<string, object?> entry = Assert.Single(target.AdditionalData);
        Assert.Equal("goog:url", entry.Key);
        Assert.Equal("https://example.com/path", entry.Value);

        target.Url = null;
        Assert.Null(target.Url);
        Assert.Empty(target.AdditionalData);
    }
}
