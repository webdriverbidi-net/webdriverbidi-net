namespace WebDriverBiDi.Chromium.Network;

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using WebDriverBiDi.Network;

public class CookieExtensionsTests
{
    [Fact]
    public void TestCanReadProperties()
    {
        Cookie? target = JsonSerializer.Deserialize<Cookie>(CreateJson(""","goog:session":true,"goog:priority":"High","goog:sourcePort":443,"goog:sourceScheme":"Secure" """), new JsonSerializerOptions { TypeInfoResolver = new DefaultJsonTypeInfoResolver() });
        Assert.NotNull(target);
        Assert.True(target.IsSession);
        Assert.Equal(CookiePriority.High, target.Priority);
        Assert.Equal(443, target.SourcePort);
        Assert.Equal(CookieSourceScheme.Secure, target.SourceScheme);
    }

    [Fact]
    public void TestPropertiesAreNullWhenNotSent()
    {
        Cookie? target = JsonSerializer.Deserialize<Cookie>(CreateJson(string.Empty), new JsonSerializerOptions { TypeInfoResolver = new DefaultJsonTypeInfoResolver() });
        Assert.NotNull(target);
        Assert.Null(target.IsSession);
        Assert.Null(target.Priority);
        Assert.Null(target.SourcePort);
        Assert.Null(target.SourceScheme);
    }

    [Fact]
    public void TestPropertiesAreNullForUnknownValues()
    {
        Cookie? target = JsonSerializer.Deserialize<Cookie>(CreateJson(""","goog:session":"yes","goog:priority":"Other","goog:sourcePort":"443","goog:sourceScheme":1 """), new JsonSerializerOptions { TypeInfoResolver = new DefaultJsonTypeInfoResolver() });
        Assert.NotNull(target);
        Assert.Null(target.IsSession);
        Assert.Null(target.Priority);
        Assert.Null(target.SourcePort);
        Assert.Null(target.SourceScheme);
    }

    [Theory]
    [InlineData("Low", CookiePriority.Low)]
    [InlineData("Medium", CookiePriority.Medium)]
    [InlineData("High", CookiePriority.High)]
    public void TestCanReadPriority(string value, CookiePriority expected)
    {
        Cookie? target = JsonSerializer.Deserialize<Cookie>(CreateJson($",\"goog:priority\":\"{value}\""), new JsonSerializerOptions { TypeInfoResolver = new DefaultJsonTypeInfoResolver() });
        Assert.NotNull(target);
        Assert.Equal(expected, target.Priority);
    }

    [Theory]
    [InlineData("Unset", CookieSourceScheme.Unset)]
    [InlineData("NonSecure", CookieSourceScheme.NonSecure)]
    [InlineData("Secure", CookieSourceScheme.Secure)]
    public void TestCanReadSourceScheme(string value, CookieSourceScheme expected)
    {
        Cookie? target = JsonSerializer.Deserialize<Cookie>(CreateJson($",\"goog:sourceScheme\":\"{value}\""), new JsonSerializerOptions { TypeInfoResolver = new DefaultJsonTypeInfoResolver() });
        Assert.NotNull(target);
        Assert.Equal(expected, target.SourceScheme);
    }

    private static string CreateJson(string additionalMembers) => $$"""{"name":"myCookie","value":{"type":"string","value":"myValue"},"domain":"example.com","path":"/","size":15,"httpOnly":false,"secure":false,"sameSite":"lax"{{additionalMembers}}}""";
}
