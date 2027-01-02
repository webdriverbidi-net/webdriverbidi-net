namespace WebDriverBiDi.Protocol;

using System.Text;
using WebDriverBiDi.TestUtilities;

/// <summary>
/// Tests of what a connection logs, and of its minimum log level.
/// </summary>
public partial class ConnectionTests
{
    [Fact]
    public async Task TestThrowingLogObserverDoesNotDisruptTheConnectionLifecycle()
    {
        // A connection used without a transport reports a failing observer through its default reporter, which
        // records it rather than throwing it. A log observer that throws on every message therefore cannot keep
        // StartAsync from completing, StopAsync from canceling the connection and waiting for its receive loop,
        // or DisposeAsync from releasing the connection's resources.
        CancellationToken testCancellationToken = TestContext.Current.CancellationToken;
        TestReportingConnection connection = new();
        connection.OnLogMessage.AddObserver(e => throw new InvalidOperationException("Simulated log observer failure"));

        await connection.StartAsync(ConnectionString, testCancellationToken);
        Assert.True(connection.IsActive);
        Task receiveLoopTask = connection.ReceiveLoopTask!;

        await connection.StopAsync(testCancellationToken);
        Assert.Equal(1, connection.StopConnectionCallCount);
        Assert.True(receiveLoopTask.IsCompleted);
        Assert.False(connection.IsActive);

        await connection.DisposeAsync();
        Assert.Equal(1, connection.DisposeCoreCallCount);
    }

    [Theory]
    [InlineData(WebDriverBiDiLogLevel.Trace, false)]
    [InlineData(WebDriverBiDiLogLevel.Debug, false)]
    [InlineData(WebDriverBiDiLogLevel.Info, true)]
    [InlineData(WebDriverBiDiLogLevel.Warn, true)]
    [InlineData(WebDriverBiDiLogLevel.Error, true)]
    [InlineData(WebDriverBiDiLogLevel.Fatal, true)]
    [Trait("Rule", "E-49")]
    public async Task TestMessagesBelowTheMinimumLevelAreNotRaised(WebDriverBiDiLogLevel level, bool expectRaised)
    {
        TestWebSocketConnection connection = new();
        LogRecorder received = new(connection.OnLogMessage);

        await connection.RaiseLogMessageEventAsync("message", level);
        await received.FlushAsync(connection.RaiseLogMessageEventAsync, TestContext.Current.CancellationToken);
        Assert.Equal(expectRaised ? 1 : 0, received.Count());
    }

    [Fact]
    public async Task TestRaisingTheLevelDeliversTheLowerLevels()
    {
        TestWebSocketConnection connection = new();
        connection.LogLevel = WebDriverBiDiLogLevel.Trace;
        LogRecorder received = new(connection.OnLogMessage);

        await connection.RaiseLogMessageEventAsync("trace", WebDriverBiDiLogLevel.Trace);
        await connection.RaiseLogMessageEventAsync("debug", WebDriverBiDiLogLevel.Debug);
        await received.FlushAsync(connection.RaiseLogMessageEventAsync, TestContext.Current.CancellationToken);
        Assert.Equal(["trace", "debug"], received.Messages);
    }

    [Fact]
    public async Task TestOffSuppressesEveryMessageIncludingFatal()
    {
        TestWebSocketConnection connection = new();
        connection.LogLevel = WebDriverBiDiLogLevel.Off;
        LogRecorder received = new(connection.OnLogMessage);

        foreach (WebDriverBiDiLogLevel level in Enum.GetValues<WebDriverBiDiLogLevel>())
        {
            // Off is included: it is suppressed as a message level in its own right, so the sweep no
            // longer has to step around it.
            await connection.RaiseLogMessageEventAsync("message", level);
        }

        connection.LogLevel = WebDriverBiDiLogLevel.Info;
        await received.FlushAsync(connection.RaiseLogMessageEventAsync, TestContext.Current.CancellationToken);
        Assert.Empty(received);
    }

    [Fact]
    public void TestIsLogLevelEnabledRequiresBothAnObserverAndAnEnabledLevel()
    {
        TestWebSocketConnection connection = new();

        // No observer: nothing would be raised whatever the level.
        Assert.False(connection.IsLogLevelEnabled(WebDriverBiDiLogLevel.Fatal));

        connection.OnLogMessage.AddObserver(e => Task.CompletedTask);
        Assert.False(connection.IsLogLevelEnabled(WebDriverBiDiLogLevel.Trace));
        Assert.False(connection.IsLogLevelEnabled(WebDriverBiDiLogLevel.Debug));
        Assert.True(connection.IsLogLevelEnabled(WebDriverBiDiLogLevel.Info));

        connection.LogLevel = WebDriverBiDiLogLevel.Trace;
        Assert.True(connection.IsLogLevelEnabled(WebDriverBiDiLogLevel.Trace));

        connection.LogLevel = WebDriverBiDiLogLevel.Off;
        Assert.False(connection.IsLogLevelEnabled(WebDriverBiDiLogLevel.Fatal));
    }

    [Fact]
    [Trait("Rule", "C-63")]
    public async Task TestProtocolTrafficIsNotLoggedAtTheDefaultLevel()
    {
        // The SEND message is composed by decoding the whole payload, so not raising it at the default
        // level is what keeps that decode from happening for every message.
        TestWebSocketConnection connection = CreateSendableConnection();
        await connection.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        LogRecorder received = new(connection.OnLogMessage);

        await connection.SendDataAsync(Encoding.UTF8.GetBytes("{\"id\":1}"), TestContext.Current.CancellationToken);
        Assert.Equal("{\"id\":1}", connection.DataSent);
        await received.FlushAsync(connection.RaiseLogMessageEventAsync, TestContext.Current.CancellationToken);
        Assert.DoesNotContain(received, log => log.Message.Contains("SEND >>>"));
    }

    [Fact]
    public async Task TestProtocolTrafficIsLoggedWhenTheLevelIsRaisedToTrace()
    {
        TestWebSocketConnection connection = CreateSendableConnection();
        await connection.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        LogRecorder received = new(connection.OnLogMessage);
        connection.LogLevel = WebDriverBiDiLogLevel.Trace;

        await connection.SendDataAsync(Encoding.UTF8.GetBytes("{\"id\":1}"), TestContext.Current.CancellationToken);
        await received.FlushAsync(connection.RaiseLogMessageEventAsync, TestContext.Current.CancellationToken);
        LogMessageEventArgs trafficLog = Assert.Single(received, log => log.Message.Contains("SEND >>>"));
        Assert.Equal(WebDriverBiDiLogLevel.Trace, trafficLog.Level);
        Assert.Contains("{\"id\":1}", trafficLog.Message);
    }

    [Fact]
    public async Task TestTheConnectionNeverRaisesAMessageAtOff()
    {
        TestWebSocketConnection connection = new();

        // Trace is the most permissive setting there is; if anything would let an Off message through,
        // this would.
        connection.LogLevel = WebDriverBiDiLogLevel.Trace;
        LogRecorder received = new(connection.OnLogMessage);

        await connection.RaiseLogMessageEventAsync("message", WebDriverBiDiLogLevel.Off);
        await received.FlushAsync(connection.RaiseLogMessageEventAsync, TestContext.Current.CancellationToken);
        Assert.Empty(received);

        // The observer is wired correctly; it is the level that was rejected.
        await connection.RaiseLogMessageEventAsync("message", WebDriverBiDiLogLevel.Trace);
        await received.FlushAsync(connection.RaiseLogMessageEventAsync, TestContext.Current.CancellationToken);
        Assert.Single(received);
    }

    /// <summary>
    /// Creates a connection that routes a send through <see cref="Connection.SendDataAsync"/>, where the
    /// traffic message is composed. The test double otherwise short-circuits to the derived send, which
    /// would skip that code entirely and let a traffic assertion pass without exercising anything.
    /// </summary>
    /// <returns>The connection.</returns>
    private static TestWebSocketConnection CreateSendableConnection()
    {
        return new TestWebSocketConnection();
    }
}
