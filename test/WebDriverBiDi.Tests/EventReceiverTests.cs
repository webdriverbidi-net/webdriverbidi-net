namespace WebDriverBiDi;

using TestUtilities;

public class EventReceiverTests
{
    [Fact]
    public async Task TestReportsWhyDriverCouldNotReadEvent()
    {
        // The status is not one the protocol defines, so the driver drops the event.
        InvalidOperationException exception = await ReceiveInvalidEventAsync("""
            {
              "type": "event",
              "method": "speculation.prefetchStatusUpdated",
              "params": { "context": "myContext", "url": "https://example.com", "status": "undefinedStatus" }
            }
            """);

        Assert.Contains("undefinedStatus", exception.Message);
    }

    [Fact]
    public async Task TestReportsEventDriverDoesNotRecognize()
    {
        InvalidOperationException exception = await ReceiveInvalidEventAsync("""{ "type": "event", "method": "speculation.undefinedEvent", "params": {} }""");

        Assert.Contains("did not recognize", exception.Message);
        Assert.Contains("speculation.undefinedEvent", exception.Message);
    }

    private static async Task<InvalidOperationException> ReceiveInvalidEventAsync(string eventJson)
    {
        TestWebSocketConnection connection = new();
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        return await Assert.ThrowsAsync<InvalidOperationException>(async () => await connection.ReceiveEventAsync(driver, driver.Speculation.OnPrefetchStatusUpdated, eventJson, TestContext.Current.CancellationToken));
    }
}
