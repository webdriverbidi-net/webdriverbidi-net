namespace WebDriverBiDi.Chromium.BrowsingContext;

using WebDriverBiDi.Protocol;
using WebDriverBiDi.TestUtilities;

public class ChromiumBrowsingContextModuleTests
{
    [Fact]
    public async Task TestGetAccessibilityTree()
    {
        TestWebSocketConnection connection = RespondingConnection.Create("""{"root":{"accessibilityId":"1","role":"RootWebArea","children":[{"accessibilityId":"2","role":"button","name":"Go","properties":{"focusable":"true"},"sharedId":"mySharedId","children":[]}]}}""");
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
        ChromiumBrowsingContextModule module = new(driver);
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);

        GetAccessibilityTreeCommandResult result = await module.GetAccessibilityTreeAsync(new GetAccessibilityTreeCommandParameters("myContext"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(connection.HasSent("goog:browsingContext.getAccessibilityTree", """{"context":"myContext"}"""), connection.DataSent);
        Assert.Equal("RootWebArea", result.Root.Role);
        AccessibilityNode button = Assert.Single(result.Root.Children);
        Assert.Equal("Go", button.Name);
        Assert.Equal("true", button.Properties?["focusable"]);
        Assert.Equal("mySharedId", button.SharedId);
    }

    [Fact]
    public async Task TestGetDeepAccessibilityTree()
    {
        // Each node takes two levels of JSON, so this is far beyond the serializer's default limit of 64.
        const int Depth = 200;
        string json = """{"accessibilityId":"leaf","children":[]}""";
        for (int i = 1; i < Depth; i++)
        {
            json = $$"""{"accessibilityId":"{{i}}","children":[{{json}}]}""";
        }

        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(RespondingConnection.Create($$"""{"root":{{json}}}""")));
        ChromiumBrowsingContextModule module = new(driver);
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);

        GetAccessibilityTreeCommandResult result = await module.GetAccessibilityTreeAsync(new GetAccessibilityTreeCommandParameters("myContext"), cancellationToken: TestContext.Current.CancellationToken);

        AccessibilityNode node = result.Root;
        for (int i = 1; i < Depth; i++)
        {
            node = Assert.Single(node.Children);
        }

        Assert.Equal("leaf", node.AccessibilityId);
    }

    [Fact]
    public async Task TestModuleCanBeRegisteredBesideTheStandardModule()
    {
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(new TestWebSocketConnection()));
        ChromiumBrowsingContextModule module = new(driver);
        driver.RegisterModule(module);
        Assert.Same(module, driver.GetModule<ChromiumBrowsingContextModule>(ChromiumBrowsingContextModule.ChromiumBrowsingContextModuleName));
    }
}
