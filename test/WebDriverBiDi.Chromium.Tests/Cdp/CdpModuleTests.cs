namespace WebDriverBiDi.Chromium.Cdp;

using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using WebDriverBiDi.Protocol;
using WebDriverBiDi.TestUtilities;

public partial class CdpModuleTests
{
    [Fact]
    public async Task TestSendCommand()
    {
        TestWebSocketConnection connection = RespondingConnection.Create("""{"result":{"product":"Chrome/159","nested":{"list":[1,2.5,null]}},"session":"mySession"}""");
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
        CdpModule module = new(driver);
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);

        SendCommandCommandResult result = await module.SendCommandAsync(new SendCommandCommandParameters("Browser.getVersion"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("mySession", result.SessionId);
        Assert.Equal("Chrome/159", result.Result["product"]);
        ReceivedDataDictionary nested = Assert.IsType<ReceivedDataDictionary>(result.Result["nested"]);
        Assert.Equal([1L, 2.5, null], Assert.IsType<ReceivedDataList>(nested["list"]));
        Assert.Same(result.Result, result.Result);
        Assert.Empty(result.AdditionalData);
    }

    [Fact]
    public async Task TestSendCommandWithEmptyResult()
    {
        TestWebSocketConnection connection = RespondingConnection.Create("""{"result":{}}""");
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
        CdpModule module = new(driver);
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);

        SendCommandCommandResult result = await module.SendCommandAsync(new SendCommandCommandParameters("Network.enable"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Empty(result.Result);
        Assert.Null(result.SessionId);
        Assert.Equal(result, result with { });
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"result":null}""")]
    [InlineData("""{"result":"text"}""")]
    [InlineData("""{"result":[1]}""")]
    public async Task TestSendCommandWithNonObjectResultThrows(string resultJson)
    {
        TestWebSocketConnection connection = RespondingConnection.Create(resultJson);
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
        CdpModule module = new(driver);
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);

        await Assert.ThrowsAsync<WebDriverBiDiSerializationException>(() => module.SendCommandAsync(new SendCommandCommandParameters("Browser.getVersion"), cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task TestGetSession()
    {
        TestWebSocketConnection connection = RespondingConnection.Create("""{"session":"mySession"}""");
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
        CdpModule module = new(driver);
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);

        GetSessionCommandResult result = await module.GetSessionAsync(new GetSessionCommandParameters("myContext"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("mySession", result.SessionId);
        Assert.Equal(result, result with { });
        Assert.True(connection.HasSent("goog:cdp.getSession", """{"context":"myContext"}"""), connection.DataSent);
    }

    [Fact]
    public async Task TestResolveRealm()
    {
        TestWebSocketConnection connection = RespondingConnection.Create("""{"executionContextId":7}""");
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
        CdpModule module = new(driver);
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);

        ResolveRealmCommandResult result = await module.ResolveRealmAsync(new ResolveRealmCommandParameters("myRealm"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(7, result.ExecutionContextId);
        Assert.Equal(result, result with { });
        Assert.True(connection.HasSent("goog:cdp.resolveRealm", """{"realm":"myRealm"}"""), connection.DataSent);
    }

    [Fact]
    public async Task TestReceivesCdpEvents()
    {
        TestWebSocketConnection connection = new();
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
        CdpModule module = new(driver);
        TaskCompletionSource<CdpEventReceivedEventArgs> received = new(TaskCreationOptions.RunContinuationsAsynchronously);
        module.OnEventReceived.AddObserver(e => received.TrySetResult(e));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);

        await connection.RaiseDataReceivedEventAsync("""{"type":"event","method":"goog:cdp.Network.requestWillBeSent","params":{"event":"Network.requestWillBeSent","params":{"request":{"url":"https://example.com"},"timestamp":5},"session":"mySession","extra":true}}""");
        CdpEventReceivedEventArgs eventArgs = await received.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.Equal("Network.requestWillBeSent", eventArgs.CdpEventName);
        Assert.Equal("mySession", eventArgs.SessionId);
        ReceivedDataDictionary request = Assert.IsType<ReceivedDataDictionary>(eventArgs.CdpParameters["request"]);
        Assert.Equal("https://example.com", request["url"]);
        Assert.Equal(5.0, Convert.ToDouble(eventArgs.CdpParameters["timestamp"]));
        Assert.Equal("extra", Assert.Single(eventArgs.AdditionalData).Key);
        Assert.Equal(eventArgs, eventArgs with { });
    }

    [Fact]
    public async Task TestReceivesCdpEventWithEmptyParameters()
    {
        TestWebSocketConnection connection = new();
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
        CdpModule module = new(driver);
        TaskCompletionSource<CdpEventReceivedEventArgs> received = new(TaskCreationOptions.RunContinuationsAsynchronously);
        module.OnEventReceived.AddObserver(e => received.TrySetResult(e));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);

        await connection.RaiseDataReceivedEventAsync("""{"type":"event","method":"goog:cdp.DOM.documentUpdated","params":{"event":"DOM.documentUpdated","params":{}}}""");
        CdpEventReceivedEventArgs eventArgs = await received.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.Empty(eventArgs.CdpParameters);
        Assert.Null(eventArgs.SessionId);
    }

    [Theory]
    [InlineData("""{"event":"Page.loadEventFired"}""")]
    [InlineData("""{"event":"Page.loadEventFired","params":null}""")]
    [InlineData("""{"event":"Page.loadEventFired","params":7}""")]
    [InlineData("""{"params":{}}""")]
    public async Task TestMalformedCdpEventIsProtocolError(string parametersJson)
    {
        TestWebSocketConnection connection = new();
        Transport transport = new(connection) { ProtocolErrorBehavior = TransportErrorBehavior.Collect };
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, transport);
        CdpModule module = new(driver);
        bool isObserved = false;
        module.OnEventReceived.AddObserver(e => { isObserved = true; });
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);

        await connection.RaiseDataReceivedEventAsync($$"""{"type":"event","method":"goog:cdp.Page.loadEventFired","params":{{parametersJson}}}""");

        // Stopping processes the messages already received before it throws what they collected.
        await Assert.ThrowsAnyAsync<Exception>(() => driver.StopAsync(TestContext.Current.CancellationToken));
        Assert.False(isObserved);
    }

    [Fact]
    public async Task TestEventNameSubscribesToWholeModule()
    {
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(new TestWebSocketConnection()));
        CdpModule module = new(driver);
        Assert.Equal("goog:cdp", module.ModuleName);
        Assert.Equal("goog:cdp", module.OnEventReceived.EventName);
    }

    [Fact]
    public async Task TestSendCommandParametersAreSerialized()
    {
        TestWebSocketConnection connection = RespondingConnection.Create("""{"result":{}}""");
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
        CdpModule module = new(driver);
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        SendCommandCommandParameters parameters = new("Domain.method") { SessionId = "mySession" };
        parameters.CdpParameters["text"] = "value";
        parameters.CdpParameters["number"] = 4;
        parameters.CdpParameters["fraction"] = 1.25;
        parameters.CdpParameters["list"] = new List<object?> { "item", 2, null };
        parameters.CdpParameters["nested"] = new Dictionary<string, object?> { ["flag"] = true };

        await module.SendCommandAsync(parameters, cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(connection.HasSent("goog:cdp.sendCommand", """{"method":"Domain.method","params":{"text":"value","number":4,"fraction":1.25,"list":["item",2,null],"nested":{"flag":true}},"session":"mySession"}"""), connection.DataSent);
    }

    [Fact]
    public async Task TestEmptyCdpParametersAndSessionAreOmitted()
    {
        TestWebSocketConnection connection = RespondingConnection.Create("""{"result":{}}""");
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
        CdpModule module = new(driver);
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);

        await module.SendCommandAsync(new SendCommandCommandParameters("Browser.getVersion"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(connection.HasSent("goog:cdp.sendCommand", """{"method":"Browser.getVersion"}"""), connection.DataSent);
    }

    [Fact]
    public async Task TestReceivedJsonOutlivesTheMessagesItArrivedIn()
    {
        TestWebSocketConnection connection = new();
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
        CdpModule module = new(driver);
        List<CdpEventReceivedEventArgs> received = [];
        TaskCompletionSource allReceived = new(TaskCreationOptions.RunContinuationsAsynchronously);
        module.OnEventReceived.AddObserver(e =>
        {
            received.Add(e);
            if (received.Count == 20)
            {
                allReceived.TrySetResult();
            }
        });
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);

        for (int i = 0; i < 20; i++)
        {
            await connection.RaiseDataReceivedEventAsync($$"""{"type":"event","method":"goog:cdp.Domain.event","params":{"event":"Domain.event","params":{"index": {{i}} } } }""");
        }

        await allReceived.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.Equal(Enumerable.Range(0, 20).Select(i => $$"""{"index": {{i}} }"""), received.Select(e => Encoding.UTF8.GetString(e.CdpParametersJson.Span)));
    }

    [Fact]
    public async Task TestDeeplyNestedResultCanBeRead()
    {
        string nestedJson = string.Concat(Enumerable.Repeat("""{"child":""", 200)) + "{}" + new string('}', 200);
        TestWebSocketConnection connection = RespondingConnection.Create($$"""{"result":{{nestedJson}}}""");
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
        CdpModule module = new(driver);
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);

        SendCommandCommandResult result = await module.SendCommandAsync(new SendCommandCommandParameters("DOM.getDocument"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(nestedJson, Encoding.UTF8.GetString(result.ResultJson.Span));
        int depth = 0;
        for (ReceivedDataDictionary node = result.Result; node.Count > 0; node = Assert.IsType<ReceivedDataDictionary>(node["child"]))
        {
            depth++;
        }

        Assert.Equal(200, depth);
    }

    [Fact]
    public async Task TestParametersCanBeJsonElementsKnownToARegisteredContext()
    {
        TestWebSocketConnection connection = RespondingConnection.Create("""{"result":{}}""");
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
        CdpModule module = new(driver);
        driver.RegisterTypeInfoResolver(JsonElementContext.Default);
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        string parametersJson = """{"big":18446744073709551616,"nested":{"list":[1,null]}}""";
        using JsonDocument document = JsonDocument.Parse(parametersJson);
        SendCommandCommandParameters parameters = new("Domain.method");
        foreach (JsonProperty property in document.RootElement.EnumerateObject())
        {
            parameters.CdpParameters[property.Name] = property.Value;
        }

        await module.SendCommandAsync(parameters, cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(connection.HasSent("goog:cdp.sendCommand", $$"""{"method":"Domain.method","params":{{parametersJson}}}"""), connection.DataSent);
    }

    [JsonSerializable(typeof(JsonElement))]
    private sealed partial class JsonElementContext : JsonSerializerContext
    {
    }
}
