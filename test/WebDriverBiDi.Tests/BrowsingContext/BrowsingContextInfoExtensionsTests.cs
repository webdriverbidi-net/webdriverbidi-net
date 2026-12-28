namespace WebDriverBiDi.BrowsingContext;

using System.Reflection;
using System.Text.Json;
using WebDriverBiDi.TestUtilities;

public class BrowsingContextInfoExtensionsTests
{
    private const string ContextJson = """
                                       {
                                         "context": "myContextId",
                                         "clientWindow": "myClientWindowId",
                                         "url": "http://example.com",
                                         "originalOpener": "openerContext",
                                         "userContext": "myUserContextId",
                                         "parent": "myParentContextId",
                                         "title": "My title",
                                         "children": [
                                           {
                                             "context": "myChildContextId",
                                             "clientWindow": "myClientWindowId",
                                             "url": "http://example.com/child",
                                             "originalOpener": null,
                                             "userContext": "myUserContextId",
                                             "children": []
                                           }
                                         ],
                                         "extraData": "myExtraData"
                                       }
                                       """;

    [Fact]
    public async Task TestConvertedContextMatchesEventWithSameData()
    {
        ContextCreatedEventArgs converted = DeserializeInfo(ContextJson).ToContextCreatedEventArgs();
        ContextCreatedEventArgs received = await ReceiveEventAsync(ContextJson);

        // Comparing every property means that one added to the event later cannot be left out of the conversion.
        foreach (PropertyInfo property in typeof(ContextCreatedEventArgs).GetProperties())
        {
            Assert.Equivalent(property.GetValue(received), property.GetValue(converted), strict: true);
        }

        Assert.Equal("myParentContextId", converted.ParentId);
        Assert.Equal("myExtraData", converted.AdditionalData["extraData"]);
        BrowsingContextInfo child = Assert.Single(converted.Children!);
        Assert.Equal("myChildContextId", child.BrowsingContextId);
        Assert.Null(converted.HasPlannedNavigation);
    }

    [Fact]
    public void TestChildContextTakesSuppliedParentId()
    {
        BrowsingContextInfo child = Assert.Single(DeserializeInfo(ContextJson).Children!);

        Assert.Null(child.ToContextCreatedEventArgs().ParentId);
        Assert.Equal("myContextId", child.ToContextCreatedEventArgs("myContextId").ParentId);
    }

    [Fact]
    public void TestReceivedParentIdIsKept()
    {
        Assert.Equal("myParentContextId", DeserializeInfo(ContextJson).ToContextCreatedEventArgs("anotherContextId").ParentId);
    }

    [Fact]
    public void TestContextWithoutEnumeratedChildrenHasNullChildren()
    {
        BrowsingContextInfo info = DeserializeInfo("""
                                                   {
                                                     "context": "myContextId",
                                                     "clientWindow": "myClientWindowId",
                                                     "url": "http://example.com",
                                                     "originalOpener": null,
                                                     "userContext": "myUserContextId",
                                                     "children": null
                                                   }
                                                   """);
        ContextCreatedEventArgs converted = info.ToContextCreatedEventArgs();
        Assert.Null(converted.Children);
        Assert.Empty(converted.AdditionalData);
    }

    private static BrowsingContextInfo DeserializeInfo(string json)
    {
        BrowsingContextInfo? info = JsonSerializer.Deserialize<BrowsingContextInfo>(json);
        Assert.NotNull(info);
        return info;
    }

    private static async Task<ContextCreatedEventArgs> ReceiveEventAsync(string contextJson)
    {
        TestWebSocketConnection connection = new();
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);

        TaskCompletionSource<ContextCreatedEventArgs> received = new(TaskCreationOptions.RunContinuationsAsynchronously);
        driver.BrowsingContext.OnContextCreated.AddObserver(received.SetResult);
        await connection.RaiseDataReceivedEventAsync($$"""{ "type": "event", "method": "browsingContext.contextCreated", "params": {{contextJson}} }""");
        return await received.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
    }
}
