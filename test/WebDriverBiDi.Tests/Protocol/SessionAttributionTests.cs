namespace WebDriverBiDi.Protocol;

using System.Diagnostics.Tracing;
using WebDriverBiDi.TestUtilities;

/// <summary>
/// Tests that an error, or a telemetry event, belongs to the session whose command or message caused it, wherever it
/// is raised from. Each test raises it after a reconnect, from a flow that belongs to the other session or to none.
/// </summary>
[Collection("EventSourceTests")]
public class SessionAttributionTests
{
    private const string EventJson = """{ "type": "event", "method": "protocol.event", "params": { "paramName": "paramValue" } }""";
    private const string Url = "ws://localhost";

    [Fact]
    public async Task TestFailureOfTaskHandedBackAfterAReconnectIsNotCollectedByTheNewSession()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TaskCompletionSource<LogMessageEventArgs> discarded = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        await using TestTransport transport = CreateTransport(connection);
        TaskCompletionSource handlerEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        EventObserver<EventReceivedEventArgs> observer = transport.OnEventReceived.AddObserver(
            _ =>
            {
                handlerEntered.TrySetResult();
                return Task.FromException(new InvalidOperationException("first session failure"));
            },
            ObservableEventHandlerOptions.RunHandlerAsynchronously);
        transport.OnLogMessage.AddObserver(e =>
        {
            if (e.Message.StartsWith("Discarded EventHandlerException error", StringComparison.Ordinal))
            {
                discarded.TrySetResult(e);
            }
        });
        observer.StartCapturingTasks();
        await transport.ConnectAsync(Url, cancellationToken);
        await connection.RaiseDataReceivedEventAsync(EventJson);
        await handlerEntered.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
        await transport.DisconnectAsync(cancellationToken);
        await transport.ConnectAsync(Url, cancellationToken);

        observer.StopCapturingTasks();

        LogMessageEventArgs logMessage = await discarded.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
        Assert.Equal(WebDriverBiDiLogLevel.Warn, logMessage.Level);
        Assert.Contains("first session failure", logMessage.Message);
        await transport.DisconnectAsync(cancellationToken);
    }

    [Fact]
    public async Task TestFailureOfLogObserverIsCollectedByTheSessionThatRaisedTheMessage()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        using TestEventListener listener = new();
        TaskCompletionSource failObserver = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int messageCount = 0;
        await using TestTransport transport = CreateTransport(new TestWebSocketConnection());
        transport.OnLogMessage.AddObserver(
            async e =>
            {
                if (e.Message == "Transport connecting" && Interlocked.Increment(ref messageCount) == 1)
                {
                    await failObserver.Task;
                    throw new InvalidOperationException("first session failure");
                }
            },
            ObservableEventHandlerOptions.RunHandlerAsynchronously);
        await transport.ConnectAsync(Url, cancellationToken);
        await transport.DisconnectAsync(cancellationToken);
        await transport.ConnectAsync(Url, cancellationToken);

        TaskCompletionSource errorReported = new(TaskCreationOptions.RunContinuationsAsynchronously);
        transport.OnEventHandlerErrorOccurred.AddObserver(_ => errorReported.TrySetResult());
        failObserver.TrySetResult();
        await errorReported.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);

        Assert.Equal(GetStartedSessionId(listener, 0), GetSessionId(Assert.Single(listener.GetEventsForEventName("EventHandlerError"))));
        await transport.DisconnectAsync(cancellationToken);
    }

    [Theory]
    [InlineData("Transport connecting")]
    [InlineData("Discarded 1 message(s) that arrived before the transport connected")]
    [InlineData("Transport disconnected")]
    public async Task TestFailureOfLogObserverDuringAnOperationIsCollected(string messagePrefix)
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TestWebSocketConnection connection = new();
        await using TestTransport transport = CreateTransport(connection);
        transport.OnLogMessage.AddObserver(e =>
        {
            if (e.Message.StartsWith(messagePrefix, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("log observer failure");
            }
        });
        await connection.RaiseDataReceivedEventAsync(EventJson);
        await transport.ConnectAsync(Url, cancellationToken);

        AggregateException exception = await Assert.ThrowsAsync<AggregateException>(async () => await transport.DisconnectAsync(cancellationToken));
        Assert.Equal("log observer failure", Assert.Single(exception.InnerExceptions).Message);
    }

    [Fact]
    public async Task TestFailureDuringSendFromAnEarlierSessionsHandlerIsCollectedByTheNewSession()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        using TestEventListener listener = new();
        TestWebSocketConnection connection = new();
        await using TestTransport transport = CreateTransport(connection);
        transport.LogLevel = WebDriverBiDiLogLevel.Debug;
        transport.OnLogMessage.AddObserver(e =>
        {
            if (e.Message.StartsWith("Sending command data", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("new session failure");
            }
        });

        await RunInFirstSessionsHandlerAfterReconnectAsync(transport, connection, async () => await transport.SendCommandAsync(new TestCommandParameters("module.command"), cancellationToken), cancellationToken);

        Assert.Equal(GetStartedSessionId(listener, 1), GetSessionId(Assert.Single(listener.GetEventsForEventName("EventHandlerError"))));
        AggregateException exception = await Assert.ThrowsAsync<AggregateException>(async () => await transport.DisconnectAsync(cancellationToken));
        Assert.Equal("new session failure", Assert.Single(exception.InnerExceptions).Message);
    }

    [Fact]
    public async Task TestFailureDuringDisconnectFromAnEarlierSessionsHandlerIsCollectedByTheNewSession()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TestWebSocketConnection connection = new();
        await using TestTransport transport = CreateTransport(connection);
        AggregateException? exception = null;

        await RunInFirstSessionsHandlerAfterReconnectAsync(
            transport,
            connection,
            async () =>
            {
                transport.OnLogMessage.AddObserver(new Action<LogMessageEventArgs>(_ => throw new InvalidOperationException("new session failure")));
                exception = await Assert.ThrowsAsync<AggregateException>(async () => await transport.DisconnectAsync(cancellationToken));
            },
            cancellationToken);

        Assert.All(exception!.InnerExceptions, innerException => Assert.Equal("new session failure", innerException.Message));
    }

    [Fact]
    public async Task TestConnectionErrorRaisedFromAnEarlierSessionsHandlerIsCreditedToTheNewSession()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        using TestEventListener listener = new();
        TestWebSocketConnection connection = new();
        await using TestTransport transport = CreateTransport(connection);

        await RunInFirstSessionsHandlerAfterReconnectAsync(transport, connection, () => connection.RaiseConnectionErrorEventAsync(new InvalidOperationException("lost")), cancellationToken);

        Assert.Equal(GetStartedSessionId(listener, 1), GetSessionId(Assert.Single(listener.GetEventsForEventName("ConnectionError"))));
    }

    [Fact]
    public async Task TestFailedConnectFromAnEarlierSessionsHandlerIsNotCreditedToThatSession()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        using TestEventListener listener = new();
        TestWebSocketConnection connection = new();
        await using TestTransport transport = CreateTransport(connection);

        await RunInFirstSessionsHandlerAfterReconnectAsync(
            transport,
            connection,
            async () =>
            {
                await transport.DisconnectAsync(cancellationToken);
                using CancellationTokenSource attemptTokenSource = new();
                connection.StartBarrierReached = new(TaskCreationOptions.RunContinuationsAsynchronously);
                connection.StartBarrier = new(TaskCreationOptions.RunContinuationsAsynchronously);
                Task connectTask = transport.ConnectAsync(Url, cancellationToken);
                await connection.StartBarrierReached.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
                connection.StartBarrier.SetException(new InvalidOperationException("cannot connect"));
                await Assert.ThrowsAsync<InvalidOperationException>(async () => await connectTask);
            },
            cancellationToken);

        string sessionId = GetSessionId(Assert.Single(listener.GetEventsForEventName("ConnectionError")));
        Assert.DoesNotContain(sessionId, listener.GetEventsForEventName("TransportStarted").Select(GetSessionId));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TestCommandTimeoutIsCreditedToTheSessionTheCommandWasSentIn(bool isSendBlocked)
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TimeSpan commandTimeout = TimeSpan.FromSeconds(10);
        using TestEventListener listener = new();
        TestTimeProvider timeProvider = new();
        TestWebSocketConnection connection = new();
        ReconnectingOnCancelTransport transport = new(connection, timeProvider);
        await using BiDiDriver driver = new(commandTimeout, transport);
        await driver.StartAsync(Url, cancellationToken);
        TaskCompletionSource sendBarrier = new(TaskCreationOptions.RunContinuationsAsynchronously);
        if (isSendBlocked)
        {
            connection.SendBarrier = sendBarrier;
        }

        try
        {
            Task commandTask = driver.ExecuteCommandAsync(new TestCommandParameters("test.command"), cancellationToken: cancellationToken);
            await timeProvider.AdvanceUntilCompletedAsync(commandTask, commandTimeout + TimeSpan.FromMilliseconds(1), cancellationToken);
            await Assert.ThrowsAsync<WebDriverBiDiTimeoutException>(async () => await commandTask);
        }
        finally
        {
            // A send left blocked would hang the driver's disposal, whose waits are on a clock nothing advances.
            sendBarrier.TrySetResult();
        }

        Assert.True(listener.WaitForEvent(e => e.EventName == "CommandTimeout", TestTimeouts.SafetyBound));
        Assert.Equal(2, listener.GetEventsForEventName("TransportStarted").Count);
        Assert.Equal(GetStartedSessionId(listener, 0), GetSessionId(Assert.Single(listener.GetEventsForEventName("CommandTimeout"))));
    }

    private static TestTransport CreateTransport(TestWebSocketConnection connection)
    {
        TestTransport transport = new(connection)
        {
            EventHandlerExceptionBehavior = TransportErrorBehavior.Collect,
        };
        transport.RegisterEventMessage<TestEventArgs>("protocol.event");
        return transport;
    }

    private static async Task RunInFirstSessionsHandlerAfterReconnectAsync(TestTransport transport, TestWebSocketConnection connection, Func<Task> action, CancellationToken cancellationToken)
    {
        TaskCompletionSource handlerEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource reconnected = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource<Task> actionStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        transport.OnEventReceived.AddObserver(
            async _ =>
            {
                handlerEntered.TrySetResult();
                await reconnected.Task;
                actionStarted.TrySetResult(action());
            },
            ObservableEventHandlerOptions.RunHandlerAsynchronously);
        await transport.ConnectAsync(Url, cancellationToken);
        await connection.RaiseDataReceivedEventAsync(EventJson);
        await handlerEntered.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
        await transport.DisconnectAsync(cancellationToken);
        await transport.ConnectAsync(Url, cancellationToken);
        reconnected.TrySetResult();
        Task actionTask = await actionStarted.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
        await actionTask.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
    }

    private static string GetStartedSessionId(TestEventListener listener, int index)
    {
        return GetSessionId(listener.GetEventsForEventName("TransportStarted")[index]);
    }

    private static string GetSessionId(EventWrittenEventArgs eventData)
    {
        return (string)eventData.Payload![1]!;
    }

    // Replaces the session between a command's cancellation and whatever the caller does next.
    private sealed class ReconnectingOnCancelTransport : TestTransport
    {
        public ReconnectingOnCancelTransport(WebSocketConnection connection, TimeProvider timeProvider)
            : base(connection, timeProvider)
        {
        }

        public override bool CancelCommand(Command command, CommandCancellationReason reason = CommandCancellationReason.Canceled)
        {
            bool isCanceled = base.CancelCommand(command, reason);
            Task.Run(this.ReconnectAsync).GetAwaiter().GetResult();
            return isCanceled;
        }

        private async Task ReconnectAsync()
        {
            await this.DisconnectAsync();
            await this.ConnectAsync(Url);
        }
    }
}
