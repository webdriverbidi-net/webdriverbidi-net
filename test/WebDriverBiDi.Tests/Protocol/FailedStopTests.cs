namespace WebDriverBiDi.Protocol;

using System.Text;
using WebDriverBiDi.TestUtilities;

/// <summary>
/// Tests that each path on which the transport stops its connection does the rest of its work when the stop throws.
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
        List<string> logMessages = [];
        TestWebSocketConnection connection = new() { BypassStop = false };
        TestTransport transport = new(connection, new TestTimeProvider()) { LogLevel = WebDriverBiDiLogLevel.Info };
        transport.RegisterEventMessage<TestEventArgs>("protocol.event");
        transport.OnEventReceived.AddObserver(async _ =>
        {
            handlerEntered.TrySetResult();
            await releaseHandler.Task;
        });
        transport.OnLogMessage.AddObserver(e => logMessages.Add(e.Message));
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
        WebDriverBiDiException exception = await Assert.ThrowsAsync<WebDriverBiDiException>(async () => await disconnectTask.WaitAsync(TestTimeouts.SafetyBound, cancellationToken));

        Assert.Equal("Simulated stop failure", exception.Message);
        Assert.Single(listener.GetEventsForEventName("MessageStatistics"));
        Assert.Contains("Transport disconnected", logMessages);
        connection.ThrowOnStop = false;
        await transport.DisposeAsync();
    }

    [Fact]
    public async Task TestTerminatedSessionThrowsTheErrorThatEndedIt()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        List<LogMessageEventArgs> logs = [];
        TestWebSocketConnection connection = new() { BypassStop = false };
        await using TestTransport transport = new(connection) { EventHandlerExceptionBehavior = TransportErrorBehavior.Terminate };
        transport.RegisterEventMessage<TestEventArgs>("protocol.event");
        transport.OnEventReceived.AddObserver(new Action<EventReceivedEventArgs>(_ => throw new InvalidOperationException("handler failure")));
        transport.OnLogMessage.AddObserver(e => logs.Add(e));
        await transport.ConnectAsync(Url, cancellationToken);
        connection.ThrowOnStop = true;
        await connection.RaiseDataReceivedEventAsync(EventJson);
        Assert.True(await transport.WaitForCollectedEventHandlerExceptionAsync(TestTimeouts.SafetyBound, TransportErrorBehavior.Terminate));

        WebDriverBiDiException exception = await Assert.ThrowsAsync<WebDriverBiDiException>(async () => await transport.SendCommandAsync(new TestCommandParameters("module.command"), cancellationToken));

        Assert.Equal("handler failure", exception.InnerException!.Message);
        Assert.Contains(logs, log => log.Level == WebDriverBiDiLogLevel.Warn && log.Message.EndsWith("Simulated stop failure", StringComparison.Ordinal));
        Assert.Equal(TransportState.Disconnected, transport.State);
        connection.ThrowOnStop = false;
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
