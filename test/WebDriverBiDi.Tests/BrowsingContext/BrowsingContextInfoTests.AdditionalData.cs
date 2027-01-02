namespace WebDriverBiDi.BrowsingContext;

using TestUtilities;
using WebDriverBiDi.Protocol;

/// <summary>
/// Tests of the additional data of each context.
/// </summary>
public partial class BrowsingContextInfoTests
{
    private const string InfoJson = """{"context":"parent","clientWindow":"window","url":"about:blank","originalOpener":null,"userContext":"default","moz:scope":"chrome","moz:name":"outer","children":[{"context":"child","clientWindow":"window","url":"about:blank","originalOpener":null,"userContext":"default","children":[],"moz:scope":"content"}]}""";

    [Fact]
    public async Task TestGetTreeExposesAdditionalDataOfEachContext()
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            await connection.RaiseDataReceivedEventAsync($$$"""{"type":"success","id":{{{e.SentCommandId}}},"result":{"contexts":[{{{InfoJson}}}]}}""");
        });
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);

        GetTreeCommandResult result = await driver.BrowsingContext.GetTreeAsync(cancellationToken: TestContext.Current.CancellationToken);

        BrowsingContextInfo info = Assert.Single(result.ContextTree);
        AssertAdditionalData(info.AdditionalData, info.Children);
        Assert.Empty(result.AdditionalData);
    }

    [Fact]
    public async Task TestContextCreatedEventExposesAdditionalData()
    {
        TestWebSocketConnection connection = new();
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
        ContextCreatedEventArgs? eventArgs = null;
        driver.BrowsingContext.OnContextCreated.AddObserver(e => { eventArgs = e; });

        EventReceivedEventArgs driverEventArgs = await RaiseEventAsync(driver, connection, "browsingContext.contextCreated");

        Assert.NotNull(eventArgs);
        AssertAdditionalData(eventArgs.AdditionalData, eventArgs.Children);
        AssertAdditionalData(driverEventArgs.AdditionalData, eventArgs.Children);
    }

    [Fact]
    public async Task TestContextDestroyedEventExposesAdditionalData()
    {
        TestWebSocketConnection connection = new();
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
        ContextDestroyedEventArgs? eventArgs = null;
        driver.BrowsingContext.OnContextDestroyed.AddObserver(e => { eventArgs = e; });

        EventReceivedEventArgs driverEventArgs = await RaiseEventAsync(driver, connection, "browsingContext.contextDestroyed");

        Assert.NotNull(eventArgs);
        AssertAdditionalData(eventArgs.AdditionalData, eventArgs.Children);
        AssertAdditionalData(driverEventArgs.AdditionalData, eventArgs.Children);
    }

    private static async Task<EventReceivedEventArgs> RaiseEventAsync(BiDiDriver driver, TestWebSocketConnection connection, string eventName)
    {
        // The driver-level event is raised after the module's own.
        TaskCompletionSource<EventReceivedEventArgs> received = new(TaskCreationOptions.RunContinuationsAsynchronously);
        driver.OnEventReceived.AddObserver(e => received.TrySetResult(e));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        await connection.RaiseDataReceivedEventAsync($$"""{"type":"event","method":"{{eventName}}","params":{{InfoJson}}}""");
        return await received.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
    }

    private static void AssertAdditionalData(ReceivedDataDictionary additionalData, IList<BrowsingContextInfo>? children)
    {
        Assert.Equal(2, additionalData.Count);
        Assert.Equal("chrome", additionalData["moz:scope"]);
        Assert.Equal("outer", additionalData["moz:name"]);
        Assert.NotNull(children);
        KeyValuePair<string, object?> childData = Assert.Single(Assert.Single(children).AdditionalData);
        Assert.Equal("moz:scope", childData.Key);
        Assert.Equal("content", childData.Value);
    }
}
