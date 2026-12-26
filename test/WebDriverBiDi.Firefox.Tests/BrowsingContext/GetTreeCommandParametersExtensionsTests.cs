namespace WebDriverBiDi.Firefox.BrowsingContext;

using WebDriverBiDi.BrowsingContext;

public class GetTreeCommandParametersExtensionsTests
{
    [Theory]
    [InlineData(BrowsingContextScope.Chrome, "chrome")]
    [InlineData(BrowsingContextScope.Content, "content")]
    public void TestCanSetScope(BrowsingContextScope value, string expected)
    {
        GetTreeCommandParameters target = new();
        Assert.Null(target.Scope);

        target.Scope = value;
        Assert.Equal(value, target.Scope);
        KeyValuePair<string, object?> entry = Assert.Single(target.AdditionalData);
        Assert.Equal("moz:scope", entry.Key);
        Assert.Equal(expected, entry.Value);

        target.Scope = null;
        Assert.Null(target.Scope);
        Assert.Empty(target.AdditionalData);
    }

    [Fact]
    public void TestScopeIsNullForUnknownValue()
    {
        GetTreeCommandParameters target = new();
        target.AdditionalData["moz:scope"] = 1.5;
        Assert.Null(target.Scope);
    }
}
