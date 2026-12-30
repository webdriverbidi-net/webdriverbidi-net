namespace WebDriverBiDi.Log;

using TestUtilities;

public class LogModuleTests
{
    [Fact]
    public async Task TestCanReceiveEntryAddedEvent()
    {
        TestWebSocketConnection connection = new();
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        LogModule module = driver.Log;

        long epochTimestamp = Convert.ToInt64((DateTime.UtcNow - DateTime.UnixEpoch).TotalMilliseconds);
        string eventJson = $$"""
                           {
                             "type": "event",
                             "method": "log.entryAdded",
                             "params": {
                               "type": "javascript",
                               "level": "debug",
                               "source": {
                                 "realm": "myRealmId",
                                 "context": "browsingContextId"
                               },
                               "text": "my log message",
                               "timestamp": {{epochTimestamp}},
                               "stackTrace": {
                                 "callFrames": [] 
                               }
                             }
                           }
                           """;
        EntryAddedEventArgs eventArgs = await connection.ReceiveEventAsync(driver, module.OnEntryAdded, eventJson, TestContext.Current.CancellationToken);

        Assert.Equal("javascript", eventArgs.Type);
        Assert.Equal("my log message", eventArgs.Text);
        Assert.IsType<JavaScriptEntryAddedEventArgs>(eventArgs);
        Assert.NotNull(eventArgs.StackTrace);
        Assert.Empty(eventArgs.StackTrace.CallFrames);
    }

    [Fact]
    public async Task TestCanReceiveEntryAddedEventForConsoleLogType()
    {
        TestWebSocketConnection connection = new();
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        LogModule module = driver.Log;

        long epochTimestamp = Convert.ToInt64((DateTime.UtcNow - DateTime.UnixEpoch).TotalMilliseconds);
        string eventJson = $$"""
                           {
                             "type": "event",
                             "method": "log.entryAdded",
                             "params": {
                               "type": "console",
                               "level": "debug",
                               "source": {
                                 "realm": "myRealmId",
                                 "context": "browsingContextId" 
                               },
                               "text": "my log message",
                               "timestamp": {{epochTimestamp}},
                               "method": "myMethod",
                               "args": [],
                               "stackTrace": {
                                 "callFrames": [] 
                               }
                             }
                           }
                           """;
        EntryAddedEventArgs eventArgs = await connection.ReceiveEventAsync(driver, module.OnEntryAdded, eventJson, TestContext.Current.CancellationToken);

        Assert.Equal("console", eventArgs.Type);
        Assert.Equal("my log message", eventArgs.Text);
        ConsoleEntryAddedEventArgs consoleEventArgs = Assert.IsType<ConsoleEntryAddedEventArgs>(eventArgs);
        Assert.Equal("myMethod", consoleEventArgs.Method);
        Assert.Empty(consoleEventArgs.Arguments);
        Assert.NotNull(eventArgs.Source);
        Assert.Equal(DateTime.UnixEpoch.AddMilliseconds(epochTimestamp), eventArgs.Timestamp);
        Assert.NotNull(eventArgs.StackTrace);
        Assert.Empty(eventArgs.StackTrace.CallFrames);
    }
}
