namespace WebDriverBiDi.Firefox.BrowsingContext;

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using WebDriverBiDi.BrowsingContext;

public class BrowsingContextInfoExtensionsTests
{
    [Fact]
    public void TestCanReadProperties()
    {
        BrowsingContextInfo? target = JsonSerializer.Deserialize<BrowsingContextInfo>(CreateJson(""","moz:name":"myName","moz:scope":"chrome" """), new JsonSerializerOptions { TypeInfoResolver = new DefaultJsonTypeInfoResolver() });
        Assert.NotNull(target);
        Assert.Equal("myName", target.Name);
        Assert.Equal(BrowsingContextScope.Chrome, target.Scope);
    }

    [Fact]
    public void TestPropertiesAreNullWhenNotSent()
    {
        BrowsingContextInfo? target = JsonSerializer.Deserialize<BrowsingContextInfo>(CreateJson(string.Empty), new JsonSerializerOptions { TypeInfoResolver = new DefaultJsonTypeInfoResolver() });
        Assert.NotNull(target);
        Assert.Null(target.Name);
        Assert.Null(target.Scope);
    }

    [Fact]
    public void TestPropertiesAreNullForUnknownValues()
    {
        BrowsingContextInfo? target = JsonSerializer.Deserialize<BrowsingContextInfo>(CreateJson(""","moz:name":1,"moz:scope":"other" """), new JsonSerializerOptions { TypeInfoResolver = new DefaultJsonTypeInfoResolver() });
        Assert.NotNull(target);
        Assert.Null(target.Name);
        Assert.Null(target.Scope);
    }

    [Theory]
    [InlineData("chrome", BrowsingContextScope.Chrome)]
    [InlineData("content", BrowsingContextScope.Content)]
    public void TestCanReadScope(string value, BrowsingContextScope expected)
    {
        BrowsingContextInfo? target = JsonSerializer.Deserialize<BrowsingContextInfo>(CreateJson($",\"moz:scope\":\"{value}\""), new JsonSerializerOptions { TypeInfoResolver = new DefaultJsonTypeInfoResolver() });
        Assert.NotNull(target);
        Assert.Equal(expected, target.Scope);
    }

    private static string CreateJson(string additionalMembers) => $$"""{"context":"myContext","clientWindow":"myWindow","url":"about:blank","originalOpener":null,"userContext":"default","children":[]{{additionalMembers}}}""";
}
