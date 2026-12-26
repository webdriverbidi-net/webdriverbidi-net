namespace WebDriverBiDi.Firefox.WebExtension;

using WebDriverBiDi.WebExtension;

public class InstallCommandParametersExtensionsTests
{
    [Fact]
    public void TestCanSetAllowPrivateBrowsing()
    {
        InstallCommandParameters target = new(new ExtensionPath("/extension"));
        Assert.Null(target.AllowPrivateBrowsing);

        target.AllowPrivateBrowsing = true;
        Assert.Equal(true, target.AllowPrivateBrowsing);
        KeyValuePair<string, object?> entry = Assert.Single(target.AdditionalData);
        Assert.Equal("moz:allowPrivateBrowsing", entry.Key);
        Assert.Equal(true, entry.Value);

        target.AllowPrivateBrowsing = null;
        Assert.Null(target.AllowPrivateBrowsing);
        Assert.Empty(target.AdditionalData);
    }

    [Fact]
    public void TestCanSetIsPermanent()
    {
        InstallCommandParameters target = new(new ExtensionPath("/extension"));
        Assert.Null(target.IsPermanent);

        target.IsPermanent = true;
        Assert.Equal(true, target.IsPermanent);
        KeyValuePair<string, object?> entry = Assert.Single(target.AdditionalData);
        Assert.Equal("moz:permanent", entry.Key);
        Assert.Equal(true, entry.Value);

        target.IsPermanent = null;
        Assert.Null(target.IsPermanent);
        Assert.Empty(target.AdditionalData);
    }
}
