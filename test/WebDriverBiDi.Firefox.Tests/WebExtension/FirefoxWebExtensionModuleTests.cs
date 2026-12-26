namespace WebDriverBiDi.Firefox.WebExtension;

using WebDriverBiDi.Protocol;
using WebDriverBiDi.TestUtilities;

public class FirefoxWebExtensionModuleTests
{
    private const string RequiredMembers = "\"id\":\"myId\",\"name\":\"My Extension\",\"version\":\"1.0\",\"manifestVersion\":3,\"isActive\":true,\"isSystem\":false,\"hidden\":true,\"temporarilyInstalled\":true";

    [Fact]
    public async Task TestListExtensions()
    {
        TestWebSocketConnection connection = RespondingConnection.Create($$$"""{"extensions":[{{{{RequiredMembers}}},"sourceURL":"file:///extension","policy":{"uuid":"myUuid","baseURL":"moz-extension://myUuid/","extensionURL":"moz-extension://myUuid/page","backgroundScripts":["background.js"]}}]}""");
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
        FirefoxWebExtensionModule module = new(driver);
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);

        ListExtensionsCommandResult result = await module.ListExtensionsAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(connection.HasSent("webExtension.moz:listExtensions", "{}"), connection.DataSent);
        ExtensionInfo extension = Assert.Single(result.Extensions);
        Assert.Equal("myId", extension.ExtensionId);
        Assert.Equal("My Extension", extension.Name);
        Assert.Equal("1.0", extension.Version);
        Assert.Equal(3UL, extension.ManifestVersion);
        Assert.True(extension.IsActive);
        Assert.False(extension.IsSystem);
        Assert.True(extension.IsHidden);
        Assert.True(extension.IsTemporarilyInstalled);
        Assert.Equal("file:///extension", extension.SourceUrl);
        Assert.NotNull(extension.Policy);
        Assert.Equal("myUuid", extension.Policy.Uuid);
        Assert.Equal("moz-extension://myUuid/", extension.Policy.BaseUrl);
        Assert.Equal("moz-extension://myUuid/page", extension.Policy.ExtensionUrl);
        Assert.Equal("background.js", Assert.Single(extension.Policy.BackgroundScripts));
        Assert.Equal(result, result with { });
        Assert.Equal(extension, extension with { });
        Assert.Equal(extension.Policy, extension.Policy with { });
    }

    [Theory]
    [InlineData("")]
    [InlineData(",\"sourceURL\":null,\"policy\":null")]
    public async Task TestOptionalMembersMayBeOmittedOrNull(string optionalMembers)
    {
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(RespondingConnection.Create($$$"""{"extensions":[{{{{RequiredMembers}}}{{{optionalMembers}}}}]}""")));
        FirefoxWebExtensionModule module = new(driver);
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);

        ListExtensionsCommandResult result = await module.ListExtensionsAsync(new ListExtensionsCommandParameters(), cancellationToken: TestContext.Current.CancellationToken);

        ExtensionInfo extension = Assert.Single(result.Extensions);
        Assert.Null(extension.SourceUrl);
        Assert.Null(extension.Policy);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"extensions":[null]}""")]
    [InlineData("""{"extensions":[{}]}""")]
    public async Task TestMalformedResultThrows(string json)
    {
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(RespondingConnection.Create(json)));
        FirefoxWebExtensionModule module = new(driver);
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);

        await Assert.ThrowsAsync<WebDriverBiDiSerializationException>(() => module.ListExtensionsAsync(cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task TestModuleCanBeRegisteredBesideTheStandardModule()
    {
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(new TestWebSocketConnection()));
        FirefoxWebExtensionModule module = new(driver);
        driver.RegisterModule(module);
        Assert.Same(module, driver.GetModule<FirefoxWebExtensionModule>(FirefoxWebExtensionModule.FirefoxWebExtensionModuleName));
    }
}
