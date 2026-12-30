namespace WebDriverBiDi.Speculation;

using TestUtilities;

public class SpeculationModuleTests
{
    [Fact]
    public async Task TestCanReceivePrefetchStatusUpdatedEvent()
    {
        TestWebSocketConnection connection = new();
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        SpeculationModule module = driver.Speculation;

        string eventJson = """
                           {
                             "type": "event",
                             "method": "speculation.prefetchStatusUpdated",
                             "params": {
                               "context": "myContext",
                               "url": "https://example.com/index.html",
                               "status": "pending"
                             }
                           }
                           """;
        PrefetchStatusUpdatedEventArgs eventArgs = await connection.ReceiveEventAsync(driver, module.OnPrefetchStatusUpdated, eventJson, TestContext.Current.CancellationToken);

        Assert.Equal("myContext", eventArgs.BrowsingContextId);
        Assert.Equal("https://example.com/index.html", eventArgs.Url);
        Assert.Equal(PreloadingStatus.Pending, eventArgs.Status);
    }
}
