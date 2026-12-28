namespace WebDriverBiDi.Firefox.Debugging;

using WebDriverBiDi.Protocol;
using WebDriverBiDi.Script;
using WebDriverBiDi.TestUtilities;

public class DebuggingModuleTests
{
    [Fact]
    public async Task TestNames()
    {
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(new TestWebSocketConnection()));
        DebuggingModule module = new(driver);
        Assert.Equal("moz:debugging", module.ModuleName);
        Assert.Equal("moz:debugging.paused", module.OnPaused.EventName);
        Assert.Equal("moz:debugging.resumed", module.OnResumed.EventName);
    }

    [Fact]
    public async Task TestEnableDebuggerForContexts()
    {
        TestWebSocketConnection connection = RespondingConnection.Create("{}");
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
        DebuggingModule module = new(driver);
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        SetDebuggerEnabledCommandParameters parameters = new() { IsDebuggerEnabled = true };
        parameters.BrowsingContextIds.Add("myContext");
        parameters.UserContextIds.Add("myUserContext");

        SetDebuggerEnabledCommandResult result = await module.SetDebuggerEnabledAsync(parameters, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(result, result with { });
        Assert.True(connection.HasSent("moz:debugging.setDebuggerEnabled", """{"enabled":true,"contexts":["myContext"],"userContexts":["myUserContext"]}"""), connection.DataSent);
    }

    [Fact]
    public async Task TestResetDebuggerEnabledSendsNullAndOmitsEmptyLists()
    {
        TestWebSocketConnection connection = RespondingConnection.Create("{}");
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
        DebuggingModule module = new(driver);
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);

        await module.SetDebuggerEnabledAsync(SetDebuggerEnabledCommandParameters.ResetDebuggerEnabled, cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(connection.HasSent("moz:debugging.setDebuggerEnabled", """{"enabled":null}"""), connection.DataSent);
        Assert.NotSame(SetDebuggerEnabledCommandParameters.ResetDebuggerEnabled, SetDebuggerEnabledCommandParameters.ResetDebuggerEnabled);
    }

    [Fact]
    public async Task TestListScripts()
    {
        TestWebSocketConnection connection = RespondingConnection.Create("""{"scripts":["https://example.com/a.js","https://example.com/b.js"]}""");
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
        DebuggingModule module = new(driver);
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);

        ListScriptsCommandResult result = await module.ListScriptsAsync(new ListScriptsCommandParameters("myContext"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(["https://example.com/a.js", "https://example.com/b.js"], result.ScriptUrls);
        Assert.Equal(result, result with { });
        Assert.True(connection.HasSent("moz:debugging.listScripts", """{"context":"myContext"}"""), connection.DataSent);
    }

    [Fact]
    public async Task TestGetScriptSource()
    {
        TestWebSocketConnection connection = RespondingConnection.Create("""{"source":"let a = 1;"}""");
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
        DebuggingModule module = new(driver);
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);

        GetScriptSourceCommandResult result = await module.GetScriptSourceAsync(new GetScriptSourceCommandParameters("myContext", "https://example.com/a.js"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("let a = 1;", result.Source);
        Assert.Equal(result, result with { });
        Assert.True(connection.HasSent("moz:debugging.getScriptSource", """{"context":"myContext","scriptUrl":"https://example.com/a.js"}"""), connection.DataSent);
    }

    [Theory]
    [InlineData(null, """{"location":{"url":"https://example.com/a.js","line":10}}""")]
    [InlineData(4UL, """{"location":{"url":"https://example.com/a.js","line":10,"column":4}}""")]
    public async Task TestSetBreakpoint(ulong? columnNumber, string expectedParameters)
    {
        TestWebSocketConnection connection = RespondingConnection.Create("""{"breakpoint":"myBreakpoint"}""");
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
        DebuggingModule module = new(driver);
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        BreakpointLocation location = new("https://example.com/a.js", 10) { ColumnNumber = columnNumber };

        SetBreakpointCommandResult result = await module.SetBreakpointAsync(new SetBreakpointCommandParameters(location), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("myBreakpoint", result.BreakpointId);
        Assert.Equal(result, result with { });
        Assert.True(connection.HasSent("moz:debugging.setBreakpoint", expectedParameters), connection.DataSent);
    }

    [Fact]
    public async Task TestRemoveBreakpoint()
    {
        TestWebSocketConnection connection = RespondingConnection.Create("{}");
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
        DebuggingModule module = new(driver);
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);

        RemoveBreakpointCommandResult result = await module.RemoveBreakpointAsync(new RemoveBreakpointCommandParameters("myBreakpoint"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(result, result with { });
        Assert.True(connection.HasSent("moz:debugging.removeBreakpoint", """{"breakpoint":"myBreakpoint"}"""), connection.DataSent);
    }

    [Fact]
    public async Task TestResume()
    {
        TestWebSocketConnection connection = RespondingConnection.Create("{}");
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
        DebuggingModule module = new(driver);
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);

        ResumeCommandResult result = await module.ResumeAsync(new ResumeCommandParameters("myContext"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(result, result with { });
        Assert.True(connection.HasSent("moz:debugging.resume", """{"context":"myContext"}"""), connection.DataSent);
    }

    [Fact]
    public async Task TestStepInto()
    {
        TestWebSocketConnection connection = RespondingConnection.Create("{}");
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
        DebuggingModule module = new(driver);
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);

        StepIntoCommandResult result = await module.StepIntoAsync(new StepIntoCommandParameters("myContext"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(result, result with { });
        Assert.True(connection.HasSent("moz:debugging.stepInto", """{"context":"myContext"}"""), connection.DataSent);
    }

    [Fact]
    public async Task TestStepOut()
    {
        TestWebSocketConnection connection = RespondingConnection.Create("{}");
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
        DebuggingModule module = new(driver);
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);

        StepOutCommandResult result = await module.StepOutAsync(new StepOutCommandParameters("myContext"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(result, result with { });
        Assert.True(connection.HasSent("moz:debugging.stepOut", """{"context":"myContext"}"""), connection.DataSent);
    }

    [Fact]
    public async Task TestStepOver()
    {
        TestWebSocketConnection connection = RespondingConnection.Create("{}");
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
        DebuggingModule module = new(driver);
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);

        StepOverCommandResult result = await module.StepOverAsync(new StepOverCommandParameters("myContext"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(result, result with { });
        Assert.True(connection.HasSent("moz:debugging.stepOver", """{"context":"myContext"}"""), connection.DataSent);
    }

    [Fact]
    public async Task TestReceivesPausedEvent()
    {
        PausedEventArgs eventArgs = await ReceivePausedEventAsync("""
            "available":{"type":"number","value":21},
            "object":{"value":[["type",{"type":"string","value":"uninitialized"}]],"type":"object"},
            "missing":{"type":"missingArguments"},
            "optimized":{"extra":[1],"type":"optimizedOut"},
            "uninitialized":{"type":"uninitialized"}
            """);

        Assert.Equal("myContext", eventArgs.BrowsingContextId);
        Assert.Equal("https://example.com/a.js", eventArgs.Url);
        Assert.Equal(10UL, eventArgs.LineNumber);
        Assert.Equal(4UL, eventArgs.ColumnNumber);
        Assert.Equal(eventArgs, eventArgs with { });

        CallFrame callFrame = Assert.Single(eventArgs.CallFrames);
        Assert.Equal("myFrame", callFrame.CallFrameId);
        Assert.Equal("work", callFrame.FunctionName);
        Assert.Equal("https://example.com/a.js", callFrame.Location.Url);
        Assert.Equal(10UL, callFrame.Location.LineNumber);
        Assert.Equal(4UL, callFrame.Location.ColumnNumber);
        Assert.Equal(callFrame, callFrame with { });
        Assert.Equal(callFrame.Location, callFrame.Location with { });

        CallFrameScope scope = Assert.Single(callFrame.ScopeChain);
        Assert.Equal("function", scope.ScopeType);
        Assert.Equal(scope, scope with { });
        Assert.Equal(5, scope.Variables.Count);

        ScopeVariable available = scope.Variables["available"];
        Assert.Equal(21, Assert.IsType<NumberRemoteValue>(available.Value).Value);
        Assert.Null(available.UnavailableReason);
        Assert.Equal(available, available with { });

        // The type is read from the object itself, not from the values within it.
        Assert.IsType<KeyValuePairCollectionRemoteValue>(scope.Variables["object"].Value);

        AssertUnavailable(ScopeVariableUnavailableReason.MissingArguments, scope.Variables["missing"]);
        AssertUnavailable(ScopeVariableUnavailableReason.OptimizedOut, scope.Variables["optimized"]);
        AssertUnavailable(ScopeVariableUnavailableReason.Uninitialized, scope.Variables["uninitialized"]);
    }

    [Fact]
    public async Task TestReceivesResumedEvent()
    {
        TestWebSocketConnection connection = new();
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
        DebuggingModule module = new(driver);
        TaskCompletionSource<ResumedEventArgs> received = new(TaskCreationOptions.RunContinuationsAsynchronously);
        module.OnResumed.AddObserver(e => received.TrySetResult(e));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);

        await connection.RaiseDataReceivedEventAsync("""{"type":"event","method":"moz:debugging.resumed","params":{"context":"myContext"}}""");
        ResumedEventArgs eventArgs = await received.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.Equal("myContext", eventArgs.BrowsingContextId);
        Assert.Equal(eventArgs, eventArgs with { });
    }

    [Theory]
    [InlineData("null")]
    [InlineData("7")]
    [InlineData("{}")]
    [InlineData("""{"type":7}""")]
    [InlineData("""{"type":"unknownMarker"}""")]
    public async Task TestMalformedScopeVariableIsProtocolError(string variableJson)
    {
        TestWebSocketConnection connection = new();
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection) { ProtocolErrorBehavior = TransportErrorBehavior.Collect });
        DebuggingModule module = new(driver);
        bool isObserved = false;
        module.OnPaused.AddObserver(e => { isObserved = true; });
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);

        await connection.RaiseDataReceivedEventAsync(CreatePausedEvent($"\"variable\":{variableJson}"));

        // Stopping processes the messages already received before it throws what they collected.
        await Assert.ThrowsAnyAsync<Exception>(() => driver.StopAsync(TestContext.Current.CancellationToken));
        Assert.False(isObserved);
    }

    [Fact]
    public async Task TestScopeVariableCannotBeSerialized()
    {
        PausedEventArgs eventArgs = await ReceivePausedEventAsync("\"variable\":{\"type\":\"uninitialized\"}");
        TestWebSocketConnection connection = RespondingConnection.Create("{}");
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
        DebuggingModule module = new(driver);
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        ResumeCommandParameters parameters = new("myContext");
        parameters.AdditionalData["variable"] = eventArgs.CallFrames[0].ScopeChain[0].Variables["variable"];

        WebDriverBiDiSerializationException exception = await Assert.ThrowsAsync<WebDriverBiDiSerializationException>(() => module.ResumeAsync(parameters, cancellationToken: TestContext.Current.CancellationToken));

        Assert.IsType<NotSupportedException>(exception.InnerException);
    }

    private static void AssertUnavailable(ScopeVariableUnavailableReason reason, ScopeVariable variable)
    {
        Assert.Equal(reason, variable.UnavailableReason);
        Assert.Null(variable.Value);
    }

    private static async Task<PausedEventArgs> ReceivePausedEventAsync(string variablesJson)
    {
        TestWebSocketConnection connection = new();
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
        DebuggingModule module = new(driver);
        TaskCompletionSource<PausedEventArgs> received = new(TaskCreationOptions.RunContinuationsAsynchronously);
        module.OnPaused.AddObserver(e => received.TrySetResult(e));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);

        await connection.RaiseDataReceivedEventAsync(CreatePausedEvent(variablesJson));
        return await received.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
    }

    private static string CreatePausedEvent(string variablesJson)
    {
        return $$$"""
            {"type":"event","method":"moz:debugging.paused","params":{"context":"myContext","url":"https://example.com/a.js","line":10,"column":4,"callFrames":[{
              "callFrameId":"myFrame","functionName":"work","location":{"url":"https://example.com/a.js","line":10,"column":4},
              "scopeChain":[{"type":"function","variables":{ {{{variablesJson}}} }}]}]}}
            """;
    }
}
