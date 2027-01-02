namespace WebDriverBiDi.Protocol;

using System.Text;
using WebDriverBiDi.TestUtilities;

/// <summary>
/// Tests that each path on which the transport stops its connection does the rest of its work when closing the connection by agreement fails.
/// </summary>
[Collection("EventSourceTests")]
public class FailedStopTests
{
    private const string EventJson = """{ "type": "event", "method": "protocol.event", "params": { "paramName": "paramValue" } }""";
    private const string Url = "ws://localhost";

    [Fact]
    public async Task TestDisconnectWaitsForReceivedMessagesAndReportsTheEndOfTheSession()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        using TestEventListener listener = new();
        TaskCompletionSource handlerEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource releaseHandler = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new() { BypassStop = false };
        TestTransport transport = new(connection, new TestTimeProvider()) { LogLevel = WebDriverBiDiLogLevel.Info };
        transport.RegisterEventMessage<TestEventArgs>("protocol.event");
        transport.OnEventReceived.AddObserver(async _ =>
        {
            handlerEntered.TrySetResult();
            await releaseHandler.Task;
        });
        LogRecorder logMessages = new(transport.OnLogMessage);
        await transport.ConnectAsync(Url, cancellationToken);
        connection.ThrowOnStop = true;
        Command pendingCommand = await transport.SendCommandAsync(new TestCommandParameters("module.command"), cancellationToken);
        await connection.RaiseDataReceivedEventAsync(EventJson);
        await handlerEntered.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);

        Task disconnectTask = transport.DisconnectAsync(cancellationToken);

        // Canceling the pending command comes after the stop and before the wait for the handler.
        await pendingCommand.WaitForCompletionAsync(Timeout.InfiniteTimeSpan, cancellationToken).WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
        Assert.False(disconnectTask.IsCompleted);
        releaseHandler.TrySetResult();
        await disconnectTask.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);

        await logMessages.WaitForAsync(log => log.Level == WebDriverBiDiLogLevel.Warn && log.Message.EndsWith("Simulated stop failure", StringComparison.Ordinal), cancellationToken);
        Assert.Single(listener.GetEventsForEventName("MessageStatistics"));
        await logMessages.WaitForAsync("Transport disconnected", cancellationToken);
        connection.ThrowOnStop = false;
        await transport.DisposeAsync();
    }

    [Fact]
    public async Task TestTerminatedSessionThrowsTheErrorThatEndedIt()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TestWebSocketConnection connection = new() { BypassStop = false };
        await using TestTransport transport = new(connection) { EventHandlerExceptionBehavior = TransportErrorBehavior.Terminate };
        transport.RegisterEventMessage<TestEventArgs>("protocol.event");
        transport.OnEventReceived.AddObserver(new Action<EventReceivedEventArgs>(_ => throw new InvalidOperationException("handler failure")));
        LogRecorder logs = new(transport.OnLogMessage);
        await transport.ConnectAsync(Url, cancellationToken);
        connection.ThrowOnStop = true;
        await connection.RaiseDataReceivedEventAsync(EventJson);
        Assert.True(await transport.WaitForCollectedEventHandlerExceptionAsync(TestTimeouts.SafetyBound, TransportErrorBehavior.Terminate));

        WebDriverBiDiException exception = await Assert.ThrowsAsync<WebDriverBiDiException>(async () => await transport.SendCommandAsync(new TestCommandParameters("module.command"), cancellationToken));

        Assert.Equal("handler failure", exception.InnerException!.Message);
        await logs.WaitForAsync(log => log.Level == WebDriverBiDiLogLevel.Warn && log.Message.EndsWith("Simulated stop failure", StringComparison.Ordinal), cancellationToken);
        Assert.Equal(TransportState.Disconnected, transport.State);
        connection.ThrowOnStop = false;
    }

    [Fact]
    public async Task TestTerminatedSessionThrowsTheErrorThatEndedItWhenEndingItFails()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection) { EventHandlerExceptionBehavior = TransportErrorBehavior.Terminate };
        transport.RegisterEventMessage<TestEventArgs>("protocol.event");
        transport.OnEventReceived.AddObserver(new Action<EventReceivedEventArgs>(_ => throw new InvalidOperationException("handler failure")));
        LogRecorder logs = new(transport.OnLogMessage);
        await transport.ConnectAsync(Url, cancellationToken);
        await connection.RaiseDataReceivedEventAsync(EventJson);
        Assert.True(await transport.WaitForCollectedEventHandlerExceptionAsync(TestTimeouts.SafetyBound, TransportErrorBehavior.Terminate));
        transport.ReleaseFailure = new WebDriverBiDiException("Simulated release failure");

        WebDriverBiDiException exception = await Assert.ThrowsAsync<WebDriverBiDiException>(async () => await transport.SendCommandAsync(new TestCommandParameters("module.command"), cancellationToken));

        Assert.Equal("handler failure", exception.InnerException!.Message);
        await logs.WaitForAsync("Unexpected exception while the session was ending: Simulated release failure", cancellationToken);
    }

    [Fact]
    public async Task TestDisconnectedConnectAttemptReturnsReceivedBuffersAndReportsTheCancellation()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TestWebSocketConnection connection = new()
        {
            BypassStop = false,
            StartBarrier = new(TaskCreationOptions.RunContinuationsAsynchronously),
            StartBarrierReached = new(TaskCreationOptions.RunContinuationsAsynchronously),
        };
        await using TestTransport transport = new(connection);
        Task connectTask = transport.ConnectAsync(Url, cancellationToken);
        await connection.StartBarrierReached.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
        TrackingMemoryOwner owner = new(Encoding.UTF8.GetBytes(EventJson));
        await connection.RaiseDataReceivedEventAsync(owner, owner.Length);

        connection.ThrowOnStop = true;
        Task disconnectTask = transport.DisconnectAsync(cancellationToken);
        connection.StartBarrier.TrySetResult();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await connectTask.WaitAsync(TestTimeouts.SafetyBound, cancellationToken));
        await disconnectTask.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
        Assert.True(owner.IsDisposed);
        connection.ThrowOnStop = false;
    }
}
