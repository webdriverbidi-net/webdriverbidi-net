namespace WebDriverBiDi.BrowsingContext;

using TestUtilities;

public class BrowsingContextModuleTests
{
    [Fact]
    public async Task TestExecuteActivateCommand()
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            string responseJson = $$"""
                                  {
                                    "type": "success",
                                    "id": {{e.SentCommandId}},
                                    "result": {}
                                  }
                                  """;
            await connection.RaiseDataReceivedEventAsync(responseJson);
        });

        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        BrowsingContextModule module = driver.BrowsingContext;

        ActivateCommandResult result = await module.ActivateAsync(new ActivateCommandParameters("myContextId"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(result);
    }

    [Fact]
    public async Task TestExecuteCaptureScreenshotCommand()
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            string responseJson = $$"""
                                  {
                                    "type": "success",
                                    "id": {{e.SentCommandId}},
                                    "result": {
                                      "data": "encodedScreenshotData"
                                    }
                                  }
                                  """;
            await connection.RaiseDataReceivedEventAsync(responseJson);
        });

        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        BrowsingContextModule module = driver.BrowsingContext;

        CaptureScreenshotCommandResult result = await module.CaptureScreenshotAsync(new CaptureScreenshotCommandParameters("myContextId"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(result);
        Assert.Equal("encodedScreenshotData", result.Data);
    }

    [Fact]
    public async Task TestExecuteCloseCommand()
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            string responseJson = $$"""
                                  {
                                    "type": "success",
                                    "id": {{e.SentCommandId}},
                                    "result": {}
                                  }
                                  """;
            await connection.RaiseDataReceivedEventAsync(responseJson);
        });

        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        BrowsingContextModule module = driver.BrowsingContext;

        CloseCommandResult result = await module.CloseAsync(new CloseCommandParameters("myContextId"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(result);
    }

    [Fact]
    public async Task TestExecuteCreateCommand()
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            string responseJson = $$"""
                                  {
                                    "type": "success",
                                    "id": {{e.SentCommandId}},
                                    "result": {
                                      "context": "myContext"
                                    }
                                  }
                                  """;
            await connection.RaiseDataReceivedEventAsync(responseJson);
        });

        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        BrowsingContextModule module = driver.BrowsingContext;

        CreateCommandResult result = await module.CreateAsync(new CreateCommandParameters(CreateType.Tab), cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(result);
        Assert.Equal("myContext", result.BrowsingContextId);
    }

    [Fact]
    public async Task TestExecuteGetTreeCommand()
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            string responseJson = $$"""
                                  {
                                    "type": "success",
                                    "id": {{e.SentCommandId}},
                                    "result": {
                                      "contexts": [
                                        {
                                          "context": "myContext",
                                          "clientWindow": "myClientWindow",
                                          "url": "https://example.com",
                                          "originalOpener": null,
                                          "userContext": "default",
                                          "children": []
                                        }
                                      ]
                                    }
                                  }
                                  """;
            await connection.RaiseDataReceivedEventAsync(responseJson);
        });

        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        BrowsingContextModule module = driver.BrowsingContext;

        GetTreeCommandResult result = await module.GetTreeAsync(new GetTreeCommandParameters(), cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(result);
        Assert.Single(result.ContextTree);

        Assert.Equal("myContext", result.ContextTree[0].BrowsingContextId);
        Assert.Equal("https://example.com", result.ContextTree[0].Url);
        IList<BrowsingContextInfo>? children = result.ContextTree[0].Children;
        Assert.NotNull(children);
        Assert.Empty(children);
    }

    [Fact]
    public async Task TestExecuteGetTreeCommandWithNoArgument()
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            string responseJson = $$"""
                                  {
                                    "type": "success",
                                    "id": {{e.SentCommandId}},
                                    "result": {
                                      "contexts": []
                                    }
                                  }
                                  """;
            await connection.RaiseDataReceivedEventAsync(responseJson);
        });

        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        BrowsingContextModule module = driver.BrowsingContext;

        GetTreeCommandResult result = await module.GetTreeAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(result);
        Assert.Empty(result.ContextTree);
    }

    [Fact]
    public async Task TestExecuteHandleUserPromptCommand()
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            string responseJson = $$"""
                                  {
                                    "type": "success",
                                    "id": {{e.SentCommandId}},
                                    "result": {}
                                  }
                                  """;
            await connection.RaiseDataReceivedEventAsync(responseJson);
        });

        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        BrowsingContextModule module = driver.BrowsingContext;

        HandleUserPromptCommandResult result = await module.HandleUserPromptAsync(new HandleUserPromptCommandParameters("myContextId"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(result);
    }

    [Fact]
    public async Task TestExecuteLocateNodesCommand()
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            string responseJson = $$"""
                                  {
                                    "type": "success",
                                    "id": {{e.SentCommandId}},
                                    "result": {
                                      "nodes": [
                                        {
                                          "type": "node",
                                          "sharedId": "mySharedId",
                                          "value": {
                                            "nodeType": 1,
                                            "nodeValue": "",
                                            "childNodeCount": 0
                                          }
                                        }
                                      ]
                                    }
                                  }
                                  """;
            await connection.RaiseDataReceivedEventAsync(responseJson);
        });

        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        BrowsingContextModule module = driver.BrowsingContext;

        LocateNodesCommandResult result = await module.LocateNodesAsync(new LocateNodesCommandParameters("myContextId", new CssLocator(".selector")), cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(result);
    }

    [Theory]
    [InlineData("""{ "sharedId": "mySharedId" }""")]
    [InlineData("""{ "type": "window", "sharedId": "mySharedId" }""")]
    public async Task TestLocateNodesCommandWithResultThatIsNotNodeThrows(string element)
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            await connection.RaiseDataReceivedEventAsync($$"""{ "type": "success", "id": {{e.SentCommandId}}, "result": { "nodes": [ {{element}} ] } }""");
        });

        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);

        WebDriverBiDiSerializationException exception = await Assert.ThrowsAsync<WebDriverBiDiSerializationException>(
            async () => await driver.BrowsingContext.LocateNodesAsync(new LocateNodesCommandParameters("myContextId", new CssLocator(".selector")), cancellationToken: TestContext.Current.CancellationToken));
        Assert.Contains("type", exception.ToString());
    }

    [Fact]
    public async Task TestExecuteNavigateCommand()
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            string responseJson = $$"""
                                  {
                                    "type": "success",
                                    "id": {{e.SentCommandId}},
                                    "result": {
                                      "navigation": "myNavigationId",
                                      "url": "https://example.com"
                                    }
                                  }
                                  """;
            await connection.RaiseDataReceivedEventAsync(responseJson);
        });

        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        BrowsingContextModule module = driver.BrowsingContext;

        NavigateCommandResult result = await module.NavigateAsync(new NavigateCommandParameters("myContext", "https://example.com") { Wait = ReadinessState.Complete }, cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(result);

        Assert.Equal("myNavigationId", result.NavigationId);
        Assert.Equal("https://example.com", result.Url);
    }

    [Fact]
    public async Task TestExecutePrintCommand()
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            string responseJson = $$"""
                                  {
                                    "type": "success",
                                    "id": {{e.SentCommandId}},
                                    "result": {
                                      "data": "encodedPdf"
                                    }
                                  }
                                  """;
            await connection.RaiseDataReceivedEventAsync(responseJson);
        });

        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        BrowsingContextModule module = driver.BrowsingContext;

        PrintCommandResult result = await module.PrintAsync(new PrintCommandParameters("myContextId"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(result);
        Assert.Equal("encodedPdf", result.Data);
    }

    [Fact]
    public async Task TestExecuteReloadCommand()
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            string responseJson = $$"""
                                  {
                                    "type": "success",
                                    "id": {{e.SentCommandId}},
                                    "result": {
                                      "navigation": "myNavigationId",
                                      "url": "https://example.com"
                                    }
                                  }
                                  """;
            await connection.RaiseDataReceivedEventAsync(responseJson);
        });

        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        BrowsingContextModule module = driver.BrowsingContext;

        ReloadCommandResult result = await module.ReloadAsync(new ReloadCommandParameters("myContext"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(result);

        Assert.Equal("myNavigationId", result.NavigationId);
        Assert.Equal("https://example.com", result.Url);
    }

    [Fact]
    public async Task TestExecuteSetBypassCSPCommand()
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            string responseJson = $$"""
                                  {
                                    "type": "success",
                                    "id": {{e.SentCommandId}},
                                    "result": {}
                                  }
                                  """;
            await connection.RaiseDataReceivedEventAsync(responseJson);
        });

        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        BrowsingContextModule module = driver.BrowsingContext;

        SetBypassCSPCommandResult result = await module.SetBypassCSPAsync(new SetBypassCSPCommandParameters(), cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(result);
    }

    [Fact]
    public async Task TestExecuteSetViewportCommand()
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            string responseJson = $$"""
                                  {
                                    "type": "success",
                                    "id": {{e.SentCommandId}},
                                    "result": {}
                                  }
                                  """;
            await connection.RaiseDataReceivedEventAsync(responseJson);
        });

        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        BrowsingContextModule module = driver.BrowsingContext;

        SetViewportCommandResult result = await module.SetViewportAsync(new SetViewportCommandParameters(), cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(result);
    }

    [Fact]
    public async Task TestExecuteStartScreencastCommand()
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            string responseJson = $$"""
                                  {
                                    "type": "success",
                                    "id": {{e.SentCommandId}},
                                    "result": {
                                      "screencast": "myScreencastId",
                                      "path": "path/to/screencast/file"
                                    }
                                  }
                                  """;
            await connection.RaiseDataReceivedEventAsync(responseJson);
        });

        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        BrowsingContextModule module = driver.BrowsingContext;

        StartScreencastCommandResult result = await module.StartScreencastAsync(new StartScreencastCommandParameters("myContextId"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(result);

        Assert.Equal("myScreencastId", result.ScreencastId);
        Assert.Equal("path/to/screencast/file", result.Path);
    }

    [Fact]
    public async Task TestExecuteStopScreencastCommand()
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            string responseJson = $$"""
                                  {
                                    "type": "success",
                                    "id": {{e.SentCommandId}},
                                    "result": {
                                      "path": "path/to/screencast/file"
                                    }
                                  }
                                  """;
            await connection.RaiseDataReceivedEventAsync(responseJson);
        });

        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        BrowsingContextModule module = driver.BrowsingContext;

        StopScreencastCommandResult result = await module.StopScreencastAsync(new StopScreencastCommandParameters("myScreencastId"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(result);

        Assert.Equal("path/to/screencast/file", result.Path);
    }

    [Fact]
    public async Task TestExecuteTraverseHistoryCommand()
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            string responseJson = $$"""
                                  {
                                    "type": "success",
                                    "id": {{e.SentCommandId}},
                                    "result": {}
                                  }
                                  """;
            await connection.RaiseDataReceivedEventAsync(responseJson);
        });

        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        BrowsingContextModule module = driver.BrowsingContext;

        TraverseHistoryCommandResult result = await module.TraverseHistoryAsync(new TraverseHistoryCommandParameters("myContextId", -3), cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(result);
    }

    [Fact]
    public async Task TestCanReceiveContextCreatedEvent()
    {
        TestWebSocketConnection connection = new();
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        BrowsingContextModule module = driver.BrowsingContext;

        string eventJson = """
                           {
                             "type": "event",
                             "method": "browsingContext.contextCreated",
                             "params": {
                               "context": "myContext",
                               "clientWindow": "myClientWindow",
                               "url": "https://example.com",
                               "originalOpener": "openerContext",
                               "userContext": "default",
                               "hasPlannedNavigation": false,
                               "children": []
                             }
                           }
                           """;
        ContextCreatedEventArgs eventArgs = await connection.ReceiveEventAsync(driver, module.OnContextCreated, eventJson, TestContext.Current.CancellationToken);

        Assert.Equal("myContext", eventArgs.BrowsingContextId);
        Assert.Equal("default", eventArgs.UserContextId);
        Assert.Equal("openerContext", eventArgs.OriginalOpenerId);
        Assert.Equal("https://example.com", eventArgs.Url);
        Assert.NotNull(eventArgs.Children);
        Assert.Empty(eventArgs.Children);
        Assert.Null(eventArgs.ParentId);
    }

    [Fact]
    public async Task TestCanReceiveContextCreatedEventWithNullChildren()
    {
        // Every conforming browsingContext.contextCreated event carries "children": null, because the
        // specification emits it with a max depth of 0. The event must be delivered, not dropped.
        TestWebSocketConnection connection = new();
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        BrowsingContextModule module = driver.BrowsingContext;

        string eventJson = """
                           {
                             "type": "event",
                             "method": "browsingContext.contextCreated",
                             "params": {
                               "context": "myContext",
                               "clientWindow": "myClientWindow",
                               "url": "https://example.com",
                               "originalOpener": "openerContext",
                               "userContext": "default",
                               "hasPlannedNavigation": false,
                               "children": null
                             }
                           }
                           """;
        ContextCreatedEventArgs eventArgs = await connection.ReceiveEventAsync(driver, module.OnContextCreated, eventJson, TestContext.Current.CancellationToken);

        Assert.Equal("myContext", eventArgs.BrowsingContextId);
        Assert.Equal("default", eventArgs.UserContextId);
        Assert.Equal("openerContext", eventArgs.OriginalOpenerId);
        Assert.Equal("https://example.com", eventArgs.Url);
        Assert.Null(eventArgs.Children);
        Assert.Null(eventArgs.ParentId);
    }

    [Fact]
    public async Task TestCanReceiveContextDestroyedEvent()
    {
        TestWebSocketConnection connection = new();
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        BrowsingContextModule module = driver.BrowsingContext;

        string eventJson = """
                           {
                             "type": "event",
                             "method": "browsingContext.contextDestroyed",
                             "params": {
                               "context": "myContext",
                               "clientWindow": "myClientWindow",
                               "url": "https://example.com",
                               "originalOpener": "openerContext",
                               "userContext": "default",
                               "children": []
                             }
                           }
                           """;
        ContextDestroyedEventArgs eventArgs = await connection.ReceiveEventAsync(driver, module.OnContextDestroyed, eventJson, TestContext.Current.CancellationToken);

        Assert.Equal("myContext", eventArgs.BrowsingContextId);
        Assert.Equal("https://example.com", eventArgs.Url);
        Assert.NotNull(eventArgs.Children);
        Assert.Empty(eventArgs.Children);
        Assert.Null(eventArgs.ParentId);
    }

    [Fact]
    public async Task TestCanReceiveDomContentLoadedEvent()
    {
        TestWebSocketConnection connection = new();
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        BrowsingContextModule module = driver.BrowsingContext;

        long epochTimestamp = Convert.ToInt64((DateTime.UtcNow - DateTime.UnixEpoch).TotalMilliseconds);
        string eventJson = $$"""
                           {
                             "type": "event",
                             "method": "browsingContext.domContentLoaded",
                             "params": {
                               "context": "myContext",
                               "url": "https://example.com",
                               "timestamp": {{epochTimestamp}},
                               "navigation": "myNavigationId"
                             }
                           }
                           """;
        NavigationEventArgs eventArgs = await connection.ReceiveEventAsync(driver, module.OnDomContentLoaded, eventJson, TestContext.Current.CancellationToken);

        Assert.Equal("myContext", eventArgs.BrowsingContextId);
        Assert.Equal("https://example.com", eventArgs.Url);
        Assert.Equal("myNavigationId", eventArgs.NavigationId);
        Assert.Equal((ulong)((ulong)(epochTimestamp)), eventArgs.EpochTimestamp);
        Assert.Equal(DateTime.UnixEpoch.AddMilliseconds(epochTimestamp), eventArgs.Timestamp);
    }

    [Fact]
    public async Task TestCanReceiveDownloadWillBeginEvent()
    {
        TestWebSocketConnection connection = new();
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        BrowsingContextModule module = driver.BrowsingContext;

        long epochTimestamp = Convert.ToInt64((DateTime.UtcNow - DateTime.UnixEpoch).TotalMilliseconds);
        string eventJson = $$"""
                           {
                             "type": "event",
                             "method": "browsingContext.downloadWillBegin",
                             "params": {
                               "context": "myContext",
                               "url": "https://example.com",
                               "timestamp": {{epochTimestamp}},
                               "navigation": "myNavigationId",
                               "download": "myDownloadId",
                               "suggestedFilename": "myFile.file"
                             }
                           }
                           """;
        DownloadWillBeginEventArgs eventArgs = await connection.ReceiveEventAsync(driver, module.OnDownloadWillBegin, eventJson, TestContext.Current.CancellationToken);

        Assert.Equal("myContext", eventArgs.BrowsingContextId);
        Assert.Equal("https://example.com", eventArgs.Url);
        Assert.Equal("myNavigationId", eventArgs.NavigationId);
        Assert.Equal((ulong)((ulong)(epochTimestamp)), eventArgs.EpochTimestamp);
        Assert.Equal(DateTime.UnixEpoch.AddMilliseconds(epochTimestamp), eventArgs.Timestamp);
        Assert.Equal("myDownloadId", eventArgs.DownloadId);
        Assert.Equal("myFile.file", eventArgs.SuggestedFileName);
    }

    [Fact]
    public async Task TestCanReceiveDownloadEndEvent()
    {
        TestWebSocketConnection connection = new();
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        BrowsingContextModule module = driver.BrowsingContext;

        long epochTimestamp = Convert.ToInt64((DateTime.UtcNow - DateTime.UnixEpoch).TotalMilliseconds);
        string eventJson = $$"""
                           {
                             "type": "event",
                             "method": "browsingContext.downloadEnd",
                             "params": {
                               "context": "myContext",
                               "url": "https://example.com",
                               "timestamp": {{epochTimestamp}},
                               "navigation": "myNavigationId",
                               "download": "myDownloadId",
                               "status": "complete",
                               "filepath": "myFile.file"
                             }
                           }
                           """;
        DownloadEndEventArgs eventArgs = await connection.ReceiveEventAsync(driver, module.OnDownloadEnd, eventJson, TestContext.Current.CancellationToken);

        Assert.Equal("myContext", eventArgs.BrowsingContextId);
        Assert.Equal("https://example.com", eventArgs.Url);
        Assert.Equal("myNavigationId", eventArgs.NavigationId);
        Assert.Equal((ulong)((ulong)(epochTimestamp)), eventArgs.EpochTimestamp);
        Assert.Equal(DateTime.UnixEpoch.AddMilliseconds(epochTimestamp), eventArgs.Timestamp);
        Assert.Equal(DownloadEndStatus.Complete, eventArgs.Status);
        Assert.Equal("myDownloadId", eventArgs.DownloadId);
        DownloadCompleteEventArgs completeEventArgs = Assert.IsType<DownloadCompleteEventArgs>(eventArgs);
        Assert.Equal("myFile.file", completeEventArgs.FilePath);
        Assert.Empty(eventArgs.AdditionalData);
    }

    [Fact]
    public async Task TestCanReceiveDownloadEndEventForCanceledDownload()
    {
        TestWebSocketConnection connection = new();
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        BrowsingContextModule module = driver.BrowsingContext;

        long epochTimestamp = Convert.ToInt64((DateTime.UtcNow - DateTime.UnixEpoch).TotalMilliseconds);
        string eventJson = $$"""
                           {
                             "type": "event",
                             "method": "browsingContext.downloadEnd",
                             "params": {
                               "context": "myContext",
                               "url": "https://example.com",
                               "timestamp": {{epochTimestamp}},
                               "navigation": "myNavigationId",
                               "download": "myDownloadId",
                               "status": "canceled"
                             }
                           }
                           """;
        DownloadEndEventArgs eventArgs = await connection.ReceiveEventAsync(driver, module.OnDownloadEnd, eventJson, TestContext.Current.CancellationToken);

        Assert.IsType<DownloadCanceledEventArgs>(eventArgs);
        Assert.Equal(DownloadEndStatus.Canceled, eventArgs.Status);
        Assert.Equal("myContext", eventArgs.BrowsingContextId);
        Assert.Equal("myDownloadId", eventArgs.DownloadId);
        Assert.Empty(eventArgs.AdditionalData);
    }

    [Fact]
    public async Task TestDownloadEndEventForCanceledDownloadExposesFilePathAsExtensionData()
    {
        // A canceled download has no filepath in the protocol, so one sent anyway is not a member of
        // DownloadCanceledEventArgs. Extension data is collected against the deserialized variant's own
        // properties, so it is reported there rather than dropped or rejected.
        TestWebSocketConnection connection = new();
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        BrowsingContextModule module = driver.BrowsingContext;

        long epochTimestamp = Convert.ToInt64((DateTime.UtcNow - DateTime.UnixEpoch).TotalMilliseconds);
        string eventJson = $$"""
                           {
                             "type": "event",
                             "method": "browsingContext.downloadEnd",
                             "params": {
                               "context": "myContext",
                               "url": "https://example.com",
                               "timestamp": {{epochTimestamp}},
                               "navigation": "myNavigationId",
                               "download": "myDownloadId",
                               "status": "canceled",
                               "filepath": "myFile.file"
                             }
                           }
                           """;
        DownloadEndEventArgs eventArgs = await connection.ReceiveEventAsync(driver, module.OnDownloadEnd, eventJson, TestContext.Current.CancellationToken);

        Assert.IsType<DownloadCanceledEventArgs>(eventArgs);
        Assert.Single(eventArgs.AdditionalData);
        Assert.Equal("myFile.file", eventArgs.AdditionalData["filepath"]);
    }

    [Fact]
    public async Task TestCanReceiveFragmentNavigatedEvent()
    {
        TestWebSocketConnection connection = new();
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        BrowsingContextModule module = driver.BrowsingContext;

        long epochTimestamp = Convert.ToInt64((DateTime.UtcNow - DateTime.UnixEpoch).TotalMilliseconds);
        string eventJson = $$"""
                           {
                             "type": "event",
                             "method": "browsingContext.fragmentNavigated",
                             "params": {
                               "context": "myContext",
                               "url": "https://example.com",
                               "timestamp": {{epochTimestamp}},
                               "navigation": "myNavigationId"
                             }
                           }
                           """;
        NavigationEventArgs eventArgs = await connection.ReceiveEventAsync(driver, module.OnFragmentNavigated, eventJson, TestContext.Current.CancellationToken);

        Assert.Equal("myContext", eventArgs.BrowsingContextId);
        Assert.Equal("https://example.com", eventArgs.Url);
        Assert.Equal("myNavigationId", eventArgs.NavigationId);
        Assert.Equal((ulong)((ulong)(epochTimestamp)), eventArgs.EpochTimestamp);
        Assert.Equal(DateTime.UnixEpoch.AddMilliseconds(epochTimestamp), eventArgs.Timestamp);
    }

    [Fact]
    public async Task TestCanReceiveLoadEvent()
    {
        TestWebSocketConnection connection = new();
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        BrowsingContextModule module = driver.BrowsingContext;

        long epochTimestamp = Convert.ToInt64((DateTime.UtcNow - DateTime.UnixEpoch).TotalMilliseconds);
        string eventJson = $$"""
                           {
                             "type": "event",
                             "method": "browsingContext.load",
                             "params": {
                               "context": "myContext",
                               "url": "https://example.com",
                               "timestamp": {{epochTimestamp}},
                               "navigation": "myNavigationId"
                             }
                           }
                           """;
        NavigationEventArgs eventArgs = await connection.ReceiveEventAsync(driver, module.OnLoad, eventJson, TestContext.Current.CancellationToken);

        Assert.Equal("myContext", eventArgs.BrowsingContextId);
        Assert.Equal("https://example.com", eventArgs.Url);
        Assert.Equal("myNavigationId", eventArgs.NavigationId);
        Assert.Equal((ulong)((ulong)(epochTimestamp)), eventArgs.EpochTimestamp);
        Assert.Equal(DateTime.UnixEpoch.AddMilliseconds(epochTimestamp), eventArgs.Timestamp);
    }

    [Fact]
    public async Task TestCanReceiveNavigationAbortedEvent()
    {
        TestWebSocketConnection connection = new();
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        BrowsingContextModule module = driver.BrowsingContext;

        long epochTimestamp = Convert.ToInt64((DateTime.UtcNow - DateTime.UnixEpoch).TotalMilliseconds);
        string eventJson = $$"""
                           {
                             "type": "event",
                             "method": "browsingContext.navigationAborted",
                             "params": {
                               "context": "myContext",
                               "url": "https://example.com",
                               "timestamp": {{epochTimestamp}},
                               "navigation": "myNavigationId"
                             }
                           }
                           """;
        NavigationEventArgs eventArgs = await connection.ReceiveEventAsync(driver, module.OnNavigationAborted, eventJson, TestContext.Current.CancellationToken);

        Assert.Equal("myContext", eventArgs.BrowsingContextId);
        Assert.Equal("https://example.com", eventArgs.Url);
        Assert.Equal("myNavigationId", eventArgs.NavigationId);
        Assert.Equal((ulong)((ulong)(epochTimestamp)), eventArgs.EpochTimestamp);
        Assert.Equal(DateTime.UnixEpoch.AddMilliseconds(epochTimestamp), eventArgs.Timestamp);
    }

    [Fact]
    public async Task TestCanReceiveNavigationCommittedEvent()
    {
        TestWebSocketConnection connection = new();
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        BrowsingContextModule module = driver.BrowsingContext;

        long epochTimestamp = Convert.ToInt64((DateTime.UtcNow - DateTime.UnixEpoch).TotalMilliseconds);
        string eventJson = $$"""
                           {
                             "type": "event",
                             "method": "browsingContext.navigationCommitted",
                             "params": {
                               "context": "myContext",
                               "url": "https://example.com",
                               "timestamp": {{epochTimestamp}},
                               "navigation": "myNavigationId"
                             }
                           }
                           """;
        NavigationEventArgs eventArgs = await connection.ReceiveEventAsync(driver, module.OnNavigationCommitted, eventJson, TestContext.Current.CancellationToken);

        Assert.Equal("myContext", eventArgs.BrowsingContextId);
        Assert.Equal("https://example.com", eventArgs.Url);
        Assert.Equal("myNavigationId", eventArgs.NavigationId);
        Assert.Equal((ulong)((ulong)(epochTimestamp)), eventArgs.EpochTimestamp);
        Assert.Equal(DateTime.UnixEpoch.AddMilliseconds(epochTimestamp), eventArgs.Timestamp);
    }

    [Fact]
    public async Task TestCanReceiveNavigationFailedEvent()
    {
        TestWebSocketConnection connection = new();
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        BrowsingContextModule module = driver.BrowsingContext;

        long epochTimestamp = Convert.ToInt64((DateTime.UtcNow - DateTime.UnixEpoch).TotalMilliseconds);
        string eventJson = $$"""
                           {
                             "type": "event",
                             "method": "browsingContext.navigationFailed",
                             "params": {
                               "context": "myContext",
                               "url": "https://example.com",
                               "timestamp": {{epochTimestamp}},
                               "navigation": "myNavigationId"
                             }
                           }
                           """;
        NavigationEventArgs eventArgs = await connection.ReceiveEventAsync(driver, module.OnNavigationFailed, eventJson, TestContext.Current.CancellationToken);

        Assert.Equal("myContext", eventArgs.BrowsingContextId);
        Assert.Equal("https://example.com", eventArgs.Url);
        Assert.Equal("myNavigationId", eventArgs.NavigationId);
        Assert.Equal((ulong)((ulong)(epochTimestamp)), eventArgs.EpochTimestamp);
        Assert.Equal(DateTime.UnixEpoch.AddMilliseconds(epochTimestamp), eventArgs.Timestamp);
    }

    [Fact]
    public async Task TestCanReceiveNavigationStartedEvent()
    {
        TestWebSocketConnection connection = new();
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        BrowsingContextModule module = driver.BrowsingContext;

        long epochTimestamp = Convert.ToInt64((DateTime.UtcNow - DateTime.UnixEpoch).TotalMilliseconds);
        string eventJson = $$"""
                           {
                             "type": "event",
                             "method": "browsingContext.navigationStarted",
                             "params": {
                               "context": "myContext",
                               "url": "https://example.com",
                               "timestamp": {{epochTimestamp}},
                               "navigation": "myNavigationId"
                             }
                           }
                           """;
        NavigationEventArgs eventArgs = await connection.ReceiveEventAsync(driver, module.OnNavigationStarted, eventJson, TestContext.Current.CancellationToken);

        Assert.Equal("myContext", eventArgs.BrowsingContextId);
        Assert.Equal("https://example.com", eventArgs.Url);
        Assert.Equal("myNavigationId", eventArgs.NavigationId);
        Assert.Equal((ulong)((ulong)(epochTimestamp)), eventArgs.EpochTimestamp);
        Assert.Equal(DateTime.UnixEpoch.AddMilliseconds(epochTimestamp), eventArgs.Timestamp);
    }

    [Fact]
    public async Task TestCanReceiveHistoryUpdatedEvent()
    {
        TestWebSocketConnection connection = new();
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        BrowsingContextModule module = driver.BrowsingContext;

        string eventJson = """
                           {
                             "type": "event",
                             "method": "browsingContext.historyUpdated",
                             "params": {
                               "context": "myContext",
                               "url": "https://example.com",
                               "timestamp": 300
                             }
                           }
                           """;
        HistoryUpdatedEventArgs eventArgs = await connection.ReceiveEventAsync(driver, module.OnHistoryUpdated, eventJson, TestContext.Current.CancellationToken);

        Assert.Equal("myContext", eventArgs.BrowsingContextId);
        Assert.Equal("https://example.com", eventArgs.Url);
    }

    [Fact]
    public async Task TestCanReceiveUserPromptClosedEvent()
    {
        TestWebSocketConnection connection = new();
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        BrowsingContextModule module = driver.BrowsingContext;

        string eventJson = """
                           {
                             "type": "event",
                             "method": "browsingContext.userPromptClosed",
                             "params": {
                               "context": "myContext",
                               "type": "confirm",
                               "accepted": true,
                               "userText": "my prompt text"
                             }
                           }
                           """;
        UserPromptClosedEventArgs eventArgs = await connection.ReceiveEventAsync(driver, module.OnUserPromptClosed, eventJson, TestContext.Current.CancellationToken);

        Assert.Equal("myContext", eventArgs.BrowsingContextId);
        Assert.Equal(UserPromptType.Confirm, eventArgs.PromptType);
        Assert.True(eventArgs.IsAccepted);
        Assert.Equal("my prompt text", eventArgs.UserText);
    }

    [Fact]
    public async Task TestCanReceiveUserPromptOpenedEvent()
    {
        TestWebSocketConnection connection = new();
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        BrowsingContextModule module = driver.BrowsingContext;

        string eventJson = """
                           {
                             "type": "event",
                             "method": "browsingContext.userPromptOpened",
                             "params": {
                               "context": "myContext",
                               "type": "confirm",
                               "handler": "accept",
                               "message": "my message text"
                             }
                           }
                           """;
        UserPromptOpenedEventArgs eventArgs = await connection.ReceiveEventAsync(driver, module.OnUserPromptOpened, eventJson, TestContext.Current.CancellationToken);

        Assert.Equal("myContext", eventArgs.BrowsingContextId);
        Assert.Equal(UserPromptType.Confirm, eventArgs.PromptType);
        Assert.Equal("my message text", eventArgs.Message);
    }
}
