namespace WebDriverBiDi.Protocol;

using System.Net.WebSockets;
using PinchHitter;
using WebDriverBiDi.TestUtilities;

/// <summary>
/// Tests that an operation held up while its session ends, and another begins, leaves the new session alone.
/// </summary>
public class SessionReplacementTests
{
    private const string EventJson = """{ "type": "event", "method": "protocol.event", "params": { "paramName": "paramValue" } }""";

    [Fact]
    public async Task TestDisconnectThatWaitedDoesNotEndTheNextSession()
    {
        CancellationToken testCancellationToken = TestContext.Current.CancellationToken;
        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection);
        await transport.ConnectAsync("ws://first", testCancellationToken);
        ReplaceSessionDuringNextLockWait(transport, testCancellationToken);

        await transport.DisconnectAsync(testCancellationToken);

        await AssertSessionIsUntouchedAsync(transport, connection, testCancellationToken);
    }

    [Fact]
    public async Task TestTerminatingSendThatWaitedDoesNotEndTheNextSession()
    {
        CancellationToken testCancellationToken = TestContext.Current.CancellationToken;
        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection)
        {
            EventHandlerExceptionBehavior = TransportErrorBehavior.Terminate,
        };
        transport.RegisterEventMessage<TestEventArgs>("protocol.event");
        transport.OnEventReceived.AddObserver(new Action<EventReceivedEventArgs>(_ => throw new InvalidOperationException("Simulated handler failure")));
        await transport.ConnectAsync("ws://first", testCancellationToken);
        await connection.RaiseDataReceivedEventAsync(EventJson);
        Assert.True(await transport.WaitForCollectedEventHandlerExceptionAsync(TestTimeouts.SafetyBound, TransportErrorBehavior.Terminate));
        ReplaceSessionDuringNextLockWait(transport, testCancellationToken);

        // The failure describes the session that was terminated, although a new one has reset the reason since.
        WebDriverBiDiException exception = await Assert.ThrowsAsync<WebDriverBiDiException>(async () => await transport.SendCommandAsync(new TestCommandParameters("module.command"), testCancellationToken));
        Assert.Equal("Simulated handler failure", exception.InnerException!.Message);
        Assert.Contains("Unhandled exception in user event handler", exception.Message);

        await AssertSessionIsUntouchedAsync(transport, connection, testCancellationToken);
    }

    [Fact]
    public async Task TestConnectionLossIsNotReportedOnceANewSessionHasBegun()
    {
        CancellationToken testCancellationToken = TestContext.Current.CancellationToken;
        TaskCompletionSource handlerEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource releaseHandler = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource<LogMessageEventArgs> lossLogged = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int lossCount = 0;
        TestTimeProvider timeProvider = new();
        TestWebSocketConnection connection = new();
        TestTransport transport = new(connection, timeProvider);
        transport.RegisterEventMessage<TestEventArgs>("protocol.event");
        transport.OnEventReceived.AddObserver(async _ =>
        {
            handlerEntered.TrySetResult();
            await releaseHandler.Task;
        });
        transport.OnConnectionLost.AddObserver(_ =>
        {
            Interlocked.Increment(ref lossCount);
        });
        transport.OnLogMessage.AddObserver(e =>
        {
            if (e.Message.Contains("is not reported, because a new session has begun"))
            {
                lossLogged.TrySetResult(e);
            }
        });
        await transport.ConnectAsync("ws://localhost", testCancellationToken);
        await connection.RaiseDataReceivedEventAsync(EventJson);
        await handlerEntered.Task.WaitAsync(TestTimeouts.SafetyBound, testCancellationToken);
        await connection.RaiseRemoteDisconnectedEventAsync();

        // The handler holds up the lost session's loop until the reconnect gives up waiting for it.
        Task reconnectTask = transport.ConnectAsync("ws://localhost", testCancellationToken);
        await timeProvider.AdvanceUntilCompletedAsync(reconnectTask, transport.ShutdownTimeout + TimeSpan.FromMilliseconds(1), testCancellationToken);
        await reconnectTask;
        releaseHandler.TrySetResult();

        LogMessageEventArgs logMessage = await lossLogged.Task.WaitAsync(TestTimeouts.SafetyBound, testCancellationToken);
        Assert.Equal(WebDriverBiDiLogLevel.Warn, logMessage.Level);
        Assert.Contains("Remote end closed the connection", logMessage.Message);
        Assert.Equal(0, lossCount);
        Assert.Equal(TransportState.Connected, transport.State);
        await transport.DisconnectAsync(testCancellationToken);
    }

    [Fact]
    public async Task TestDataHeldUpBeforeSendingIsNotSentInTheNextSession()
    {
        CancellationToken testCancellationToken = TestContext.Current.CancellationToken;
        await using TestReportingConnection connection = new() { LogLevel = WebDriverBiDiLogLevel.Trace };
        LogGate gate = new(connection, "SEND >>>");
        await connection.StartAsync("custom://first", testCancellationToken);
        Task sendTask = connection.SendDataAsync("data"u8.ToArray(), testCancellationToken);
        await gate.Entered.WaitAsync(TestTimeouts.SafetyBound, testCancellationToken);

        await connection.StopAsync(testCancellationToken);
        await connection.StartAsync("custom://second", testCancellationToken);
        gate.Release();

        WebDriverBiDiConnectionException exception = await Assert.ThrowsAsync<WebDriverBiDiConnectionException>(async () => await sendTask);
        Assert.Contains("was closed before the send could be completed", exception.Message);
        Assert.True(connection.IsActive);
    }

    [Fact]
    public async Task TestStopHeldUpBeforeItBeginsDoesNotStopTheNextSession()
    {
        CancellationToken testCancellationToken = TestContext.Current.CancellationToken;
        await using TestReportingConnection connection = new();
        await connection.StartAsync("custom://first", testCancellationToken);
        LogGate gate = new(connection, "Closing");
        Task heldStopTask = connection.StopAsync(testCancellationToken);
        await gate.Entered.WaitAsync(TestTimeouts.SafetyBound, testCancellationToken);

        await connection.StopAsync(testCancellationToken);
        await connection.StartAsync("custom://second", testCancellationToken);
        gate.Release();
        await heldStopTask;

        Assert.Equal(1, connection.StopConnectionCallCount);
        Assert.True(connection.IsActive);
        Assert.Equal("custom://second", connection.ConnectionString);
    }

    [Fact]
    public async Task TestStopHeldUpWhileClosingDoesNotStopTheNextSession()
    {
        CancellationToken testCancellationToken = TestContext.Current.CancellationToken;
        TaskCompletionSource releaseStop = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestTimeProvider timeProvider = new();
        int timeoutCount = 0;
        await using TestReportingConnection connection = new(timeProvider) { FirstStopBarrier = releaseStop.Task };
        connection.OnLogMessage.AddObserver(e =>
        {
            if (e.Message.StartsWith("Timed out waiting", StringComparison.Ordinal))
            {
                Interlocked.Increment(ref timeoutCount);
            }
        });
        await connection.StartAsync("custom://first", testCancellationToken);
        Task heldStopTask = connection.StopAsync(testCancellationToken);

        await connection.StopAsync(testCancellationToken);
        await connection.StartAsync("custom://second", testCancellationToken);
        releaseStop.TrySetResult();
        await heldStopTask.WaitAsync(TestTimeouts.SafetyBound, testCancellationToken);

        // The clock is virtual, so a stop that waited for the new session's loop would not have returned.
        Assert.Equal(0, timeoutCount);
        Assert.True(connection.IsActive);
        Assert.Equal("custom://second", connection.ConnectionString);
    }

    [Fact]
    public async Task TestCloseFrameThatFailsLateDoesNotAbortTheNextSession()
    {
        CancellationToken testCancellationToken = TestContext.Current.CancellationToken;
        await using Server server = new();
        await server.StartAsync();
        TaskCompletionSource closeFrameHeld = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource releaseCloseFrame = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await using TestWebSocketConnection connection = new()
        {
            BypassStart = false,
            BypassStop = false,
            BypassDataSend = false,
            CloseFrameFailure = new WebSocketException("Simulated close frame failure"),
            CloseFrameBarrier = async () =>
            {
                closeFrameHeld.TrySetResult();
                await releaseCloseFrame.Task;
            },
        };
        string url = $"ws://127.0.0.1:{server.Port}";
        await connection.StartAsync(url, testCancellationToken);
        Task heldStopTask = connection.StopAsync(testCancellationToken);
        await closeFrameHeld.Task.WaitAsync(TestTimeouts.SafetyBound, testCancellationToken);

        await connection.StopAsync(testCancellationToken);
        await connection.StartAsync(url, testCancellationToken);
        releaseCloseFrame.TrySetResult();
        await heldStopTask.WaitAsync(TestTimeouts.SafetyBound, testCancellationToken);

        Assert.True(connection.IsActive);
        Assert.Equal(WebSocketState.Open, connection.CreatedClientWebSockets[^1].State);
        Assert.Equal(url, connection.ConnectionString);
    }

    /// <summary>
    /// Disconnects and reconnects, and sends a command, while the next operation waits for the connection lock.
    /// </summary>
    private static void ReplaceSessionDuringNextLockWait(TestTransport transport, CancellationToken cancellationToken)
    {
        transport.BeforeAcquireLockCallback = async () =>
        {
            transport.BeforeAcquireLockCallback = null;
            await transport.DisconnectAsync(cancellationToken);
            await transport.ConnectAsync("ws://second", cancellationToken);
            await transport.SendCommandAsync(new TestCommandParameters("module.duringWait"), cancellationToken);
        };
    }

    private static async Task AssertSessionIsUntouchedAsync(TestTransport transport, TestWebSocketConnection connection, CancellationToken cancellationToken, int earlierStopCount = 1)
    {
        Assert.Equal(TransportState.Connected, transport.State);
        Assert.Equal(1, transport.PendingCommandCount);
        Assert.Equal(earlierStopCount, connection.StopCallCount);
        Assert.Equal("ws://second", connection.ConnectionString);
        await transport.SendCommandAsync(new TestCommandParameters("module.afterWait"), cancellationToken);
        Assert.Equal(2, transport.PendingCommandCount);
    }

    [Fact]
    public async Task TestConnectWaitsForADisconnectStillInterruptingASendOfTheLastSession()
    {
        CancellationToken testCancellationToken = TestContext.Current.CancellationToken;
        TaskCompletionSource sendEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource releaseSend = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new()
        {
            SendWebSocketDataOverride = async _ =>
            {
                sendEntered.TrySetResult();
                await releaseSend.Task;
            },
        };
        await using TestTransport transport = new(connection);
        Task connectIsWaiting = ObserveConnectWaiting(transport);
        LogGate closingGate = new(connection, "Closing");
        await transport.ConnectAsync("ws://first", testCancellationToken);
        Task sendTask = transport.SendCommandAsync(new TestCommandParameters("module.command"), testCancellationToken);
        await sendEntered.Task.WaitAsync(TestTimeouts.SafetyBound, testCancellationToken);

        // The first disconnect is held up as it stops the connection; the second ends the session meanwhile.
        Task heldDisconnectTask = transport.DisconnectAsync(testCancellationToken);
        await closingGate.Entered.WaitAsync(TestTimeouts.SafetyBound, testCancellationToken);
        connection.SendWebSocketDataOverride = null;
        releaseSend.TrySetResult();
        await sendTask.WaitAsync(TestTimeouts.SafetyBound, testCancellationToken);
        await transport.DisconnectAsync(testCancellationToken).WaitAsync(TestTimeouts.SafetyBound, testCancellationToken);
        Task connectTask = transport.ConnectAsync("ws://second", testCancellationToken);
        Task firstCompleted = await Task.WhenAny(connectIsWaiting, connectTask).WaitAsync(TestTimeouts.SafetyBound, testCancellationToken);
        closingGate.Release();
        await connectTask.WaitAsync(TestTimeouts.SafetyBound, testCancellationToken);
        await heldDisconnectTask.WaitAsync(TestTimeouts.SafetyBound, testCancellationToken);
        await transport.SendCommandAsync(new TestCommandParameters("module.newSession"), testCancellationToken);

        // Both disconnects stopped the first session's connection.
        Assert.Same(connectIsWaiting, firstCompleted);
        await AssertSessionIsUntouchedAsync(transport, connection, testCancellationToken, earlierStopCount: 2);
    }

    [Fact]
    public async Task TestTerminatingSendDoesNotEndASessionThatBeginsBeforeItsDisconnect()
    {
        CancellationToken testCancellationToken = TestContext.Current.CancellationToken;
        TestWebSocketConnection connection = new();
        await using HeldTerminationTransport transport = new(connection)
        {
            EventHandlerExceptionBehavior = TransportErrorBehavior.Terminate,
        };
        Task connectIsWaiting = ObserveConnectWaiting(transport);
        await transport.ConnectAsync("ws://first", testCancellationToken);
        transport.CaptureEventHandlerError(new InvalidOperationException("Simulated handler failure"));
        Task sendTask = Task.Run(() => transport.SendCommandAsync(new TestCommandParameters("module.command"), testCancellationToken), testCancellationToken);
        await transport.TerminationEntered.Task.WaitAsync(TestTimeouts.SafetyBound, testCancellationToken);

        await transport.DisconnectAsync(testCancellationToken).WaitAsync(TestTimeouts.SafetyBound, testCancellationToken);
        Task connectTask = transport.ConnectAsync("ws://second", testCancellationToken);
        await Task.WhenAny(connectIsWaiting, connectTask).WaitAsync(TestTimeouts.SafetyBound, testCancellationToken);
        transport.ReleaseTermination.Set();
        await Assert.ThrowsAsync<WebDriverBiDiException>(async () => await sendTask.WaitAsync(TestTimeouts.SafetyBound, testCancellationToken));
        await connectTask.WaitAsync(TestTimeouts.SafetyBound, testCancellationToken);
        await transport.SendCommandAsync(new TestCommandParameters("module.newSession"), testCancellationToken);

        await AssertSessionIsUntouchedAsync(transport, connection, testCancellationToken);
    }

    private static Task ObserveConnectWaiting(TestTransport transport)
    {
        TaskCompletionSource connectIsWaiting = new(TaskCreationOptions.RunContinuationsAsynchronously);
        transport.LogLevel = WebDriverBiDiLogLevel.Debug;
        transport.OnLogMessage.AddObserver(e =>
        {
            if (e.Message.StartsWith("Waiting for an earlier disconnect", StringComparison.Ordinal))
            {
                connectIsWaiting.TrySetResult();
            }
        });
        return connectIsWaiting.Task;
    }

    /// <summary>
    /// Holds up, on the calling thread, the disconnect with which a send ends a terminated session.
    /// </summary>
    private sealed class HeldTerminationTransport(WebSocketConnection connection) : TestTransport(connection)
    {
        public TaskCompletionSource TerminationEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public ManualResetEventSlim ReleaseTermination { get; } = new();

        protected override Task DisconnectAsync(bool throwCollectedExceptions, CancellationToken cancellationToken = default)
        {
            if (!throwCollectedExceptions && !this.ReleaseTermination.IsSet)
            {
                this.TerminationEntered.TrySetResult();
                this.ReleaseTermination.Wait(TestTimeouts.SafetyBound, CancellationToken.None);
            }

            return base.DisconnectAsync(throwCollectedExceptions, cancellationToken);
        }
    }

    /// <summary>
    /// Holds up the first operation that logs a message with a given prefix.
    /// </summary>
    private sealed class LogGate
    {
        private readonly TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int entryCount;

        public LogGate(Connection connection, string messagePrefix)
        {
            connection.OnLogMessage.AddObserver(async e =>
            {
                if (e.Message.StartsWith(messagePrefix, StringComparison.Ordinal) && Interlocked.Increment(ref this.entryCount) == 1)
                {
                    this.entered.TrySetResult();
                    await this.released.Task;
                }
            });
        }

        public Task Entered => this.entered.Task;

        public void Release()
        {
            this.released.TrySetResult();
        }
    }
}
