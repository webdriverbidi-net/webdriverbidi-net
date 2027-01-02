namespace WebDriverBiDi.Protocol;

using System.Text;
using WebDriverBiDi.TestUtilities;

/// <summary>
/// Tests the rules of the transport specification for the start and the end of a session. Each test forces the order of the
/// operations it is about, and names the rules that it checks.
/// </summary>
public class SessionLifecycleTests
{
    private const string Url = "ws://localhost";
    private const string EventJson = """{ "type": "event", "method": "protocol.event", "params": { "paramName": "paramValue" } }""";
    private const string UnknownJson = """{ "type": "unknown" }""";

    public enum Operation
    {
        Start,
        Send,
        Stop,
        CanceledStop,
        Dispose,
        RemoteDisconnect,
        ConnectionError,
        StopOfTheConnection,
        Terminate,
    }

    public static TheoryData<Operation, Operation> EndingPairs
    {
        get
        {
            TheoryData<Operation, Operation> pairs = [];
            foreach (Operation first in new Operation[] { Operation.Stop, Operation.CanceledStop, Operation.Dispose, Operation.RemoteDisconnect, Operation.ConnectionError, Operation.StopOfTheConnection, Operation.Terminate })
            {
                foreach (Operation second in Enum.GetValues<Operation>())
                {
                    pairs.Add(first, second);
                }
            }

            return pairs;
        }
    }

    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    [Theory]
    [MemberData(nameof(EndingPairs))]
    [Trait("Rule", "T-1")]
    [Trait("Rule", "T-4")]
    [Trait("Rule", "T-7")]
    [Trait("Rule", "T-15")]
    [Trait("Rule", "T-17")]
    [Trait("Rule", "T-19")]
    [Trait("Rule", "T-23")]
    [Trait("Rule", "T-36")]
    public async Task TestTheFirstCauseEndsTheSessionAndEverythingElseJoinsIt(Operation first, Operation second)
    {
        Gate stop = new();
        ScriptedConnection connection = new() { OnStop = _ => stop.PassAsync() };
        ScriptedTransport transport = new(connection) { UnknownMessageBehavior = TransportErrorBehavior.Terminate };
        EndRecorder ends = new(transport);
        await transport.ConnectAsync(Url, TestToken);
        if (first == Operation.Terminate)
        {
            await DeliverAndWaitUntilCapturedAsync(connection, transport, UnknownJson);
        }

        Task<Exception?> firstTask = PerformAsync(transport, connection, first);
        await stop.Reached;
        Assert.Equal(TransportState.Disconnecting, transport.State);
        Task<Exception?> secondTask = PerformAsync(transport, connection, second);

        Assert.Equal(TransportState.Disconnecting, transport.State);
        Assert.Equal(0, transport.PendingCommandCount);
        Assert.Equal(0, transport.IncomingQueueDepth);
        if (second is Operation.Stop or Operation.Dispose)
        {
            Assert.False(secondTask.IsCompleted);
        }

        stop.Open();
        await WithinBoundAsync(firstTask);
        Exception? secondException = await WithinBoundAsync(secondTask);
        bool isLoss = first is Operation.RemoteDisconnect or Operation.ConnectionError or Operation.StopOfTheConnection;
        await ends.WaitAsync(isLoss);
        await WithinBoundAsync(transport.DisposeAsync().AsTask());

        TransportDisconnectReason expectedReason = first switch
        {
            Operation.Dispose => TransportDisconnectReason.Disposed,
            Operation.Terminate => TransportDisconnectReason.Terminated,
            _ => isLoss ? TransportDisconnectReason.ConnectionLost : TransportDisconnectReason.Stopped,
        };
        Assert.Equal(isLoss ? [expectedReason.ToString(), "lost"] : [expectedReason.ToString()], ends.Recorded.Order());
        Assert.Equal(TransportState.Disconnected, transport.State);
        Assert.Equal(1, transport.ReleaseCount);
        Assert.Equal(1, connection.Calls.Count(call => call == "StopConnectionAsync"));
        Assert.Equal(1, connection.Calls.Count(call => call == "DisposeAsyncCore"));
        if (second is Operation.Start or Operation.Send)
        {
            Type expectedType = first == Operation.Dispose ? typeof(ObjectDisposedException) : typeof(WebDriverBiDiConnectionException);
            Assert.IsType(first == Operation.Terminate && second == Operation.Send ? typeof(WebDriverBiDiException) : expectedType, secondException);
        }
        else if (second is Operation.Dispose or Operation.RemoteDisconnect or Operation.ConnectionError or Operation.StopOfTheConnection)
        {
            Assert.Null(secondException);
        }
    }

    [Theory]
    [Trait("Rule", "T-9")]
    [Trait("Rule", "T-10")]
    [Trait("Rule", "T-11")]
    [Trait("Rule", "T-16")]
    [InlineData(Operation.Stop, false)]
    [InlineData(Operation.Stop, true)]
    [InlineData(Operation.Dispose, false)]
    [InlineData(Operation.Dispose, true)]
    public async Task TestEndingAStartInProgressWaitsForItAndCreatesNoSession(Operation operation, bool isConnectionStartStuck)
    {
        Gate start = new();
        Gate release = new();
        TestTimeProvider timeProvider = new();
        ScriptedConnection connection = new(timeProvider)
        {
            OnStart = token => isConnectionStartStuck ? start.PassAsync() : start.PassAsync(token),
        };
        ScriptedTransport transport = new(connection) { OnRelease = () => release.PassAsync() };
        EndRecorder ends = new(transport);
        Task connectTask = transport.ConnectAsync(Url, TestToken);
        await start.Reached;

        Task<Exception?> endTask = PerformAsync(transport, connection, operation);
        if (isConnectionStartStuck)
        {
            await timeProvider.AdvanceUntilCompletedAsync(release.Reached, connection.ShutdownTimeout, TestToken);
        }

        await release.Reached;
        Assert.False(endTask.IsCompleted);
        Assert.False(connectTask.IsCompleted);
        release.Open();

        Exception? exception = await Record.ExceptionAsync(() => WithinBoundAsync(connectTask));
        Assert.IsType(operation == Operation.Dispose ? typeof(ObjectDisposedException) : typeof(OperationCanceledException), exception);
        Assert.Null(await WithinBoundAsync(endTask));
        Assert.Equal(TransportState.Disconnected, transport.State);
        Assert.False(connection.IsActive);
        start.Open();
        await WithinBoundAsync(connection.Released);
        await transport.DisposeAsync();
        Assert.Empty(ends.Recorded);
        Assert.Equal(1, transport.ReleaseCount);
    }

    [Theory]
    [Trait("Rule", "T-1")]
    [Trait("Rule", "T-10")]
    [InlineData(Operation.Stop, Operation.Dispose, typeof(OperationCanceledException))]
    [InlineData(Operation.Dispose, Operation.Stop, typeof(ObjectDisposedException))]
    public async Task TestTheFirstToEndAStartInProgressDecidesItsException(Operation first, Operation second, Type expectedExceptionType)
    {
        Gate start = new();
        ScriptedConnection connection = new(new TestTimeProvider()) { OnStart = _ => start.PassAsync() };
        ScriptedTransport transport = new(connection);
        Task connectTask = transport.ConnectAsync(Url, TestToken);
        await start.Reached;

        Task<Exception?> firstTask = PerformAsync(transport, connection, first);
        Task<Exception?> secondTask = PerformAsync(transport, connection, second);
        Assert.False(connectTask.IsCompleted);
        start.Open();

        Assert.IsType(expectedExceptionType, await Record.ExceptionAsync(() => WithinBoundAsync(connectTask)));
        Assert.Null(await WithinBoundAsync(firstTask));
        Assert.Null(await WithinBoundAsync(secondTask));
    }

    [Fact]
    [Trait("Rule", "T-9")]
    [Trait("Rule", "T-44")]
    public async Task TestACanceledStartWhoseConnectionIgnoresTheTokenEndsTheTransport()
    {
        Gate start = new();
        TestTimeProvider timeProvider = new();
        ScriptedConnection connection = new(timeProvider) { OnStart = _ => start.PassAsync() };
        await using ScriptedTransport transport = new(connection);
        using CancellationTokenSource callerTokenSource = new();
        Task connectTask = transport.ConnectAsync(Url, callerTokenSource.Token);
        await start.Reached;

        callerTokenSource.Cancel();
        await timeProvider.AdvanceUntilCompletedAsync(connectTask, connection.ShutdownTimeout, TestToken);

        OperationCanceledException exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => connectTask);
        Assert.Equal(callerTokenSource.Token, exception.CancellationToken);
        WebDriverBiDiConnectionException refusal = await Assert.ThrowsAsync<WebDriverBiDiConnectionException>(() => transport.ConnectAsync(Url, TestToken));
        Assert.Contains("has ended", refusal.Message);
        start.Open();
    }

    [Theory]
    [Trait("Rule", "T-18")]
    [InlineData(Operation.Stop)]
    [InlineData(Operation.Dispose)]
    public async Task TestEndingANewTransportClosesAConnectionThatIsOpenAndEndsTheTransport(Operation operation)
    {
        ScriptedConnection connection = new();
        ScriptedTransport transport = new(connection, new TestTimeProvider());
        EndRecorder ends = new(transport);
        await connection.StartAsync(Url, TestToken);

        Assert.Null(await WithinBoundAsync(PerformAsync(transport, connection, operation)));

        Assert.False(connection.IsActive);
        Assert.Equal(1, transport.ReleaseCount);
        Exception? refusal = await PerformAsync(transport, connection, Operation.Start);
        Assert.IsType(operation == Operation.Dispose ? typeof(ObjectDisposedException) : typeof(WebDriverBiDiConnectionException), refusal);

        // The clock does not advance, so neither of these waits for anything.
        Assert.Null(await WithinBoundAsync(PerformAsync(transport, connection, Operation.Stop)));
        Assert.Null(await WithinBoundAsync(PerformAsync(transport, connection, Operation.Dispose)));
        Assert.Empty(ends.Recorded);
        Assert.Equal(1, transport.ReleaseCount);
    }

    [Theory]
    [Trait("Rule", "T-20")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TestAStopCanceledBeforeItBeginsChangesNothing(bool isStarted)
    {
        ScriptedConnection connection = new();
        await using ScriptedTransport transport = new(connection);
        if (isStarted)
        {
            await transport.ConnectAsync(Url, TestToken);
        }

        TransportState state = transport.State;
        OperationCanceledException exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => transport.DisconnectAsync(new CancellationToken(true)));

        Assert.True(exception.CancellationToken.IsCancellationRequested);
        Assert.Equal(state, transport.State);
        if (!isStarted)
        {
            await transport.ConnectAsync(Url, TestToken);
        }

        await transport.SendCommandAsync(new TestCommandParameters("module.command"), TestToken);
    }

    [Fact]
    [Trait("Rule", "T-21")]
    [Trait("Rule", "T-31")]
    public async Task TestACanceledStopAffectsNoOtherCaller()
    {
        Gate stop = new();
        CancellationToken stopToken = CancellationToken.None;
        ScriptedConnection connection = new()
        {
            OnStop = token =>
            {
                stopToken = token;
                return stop.PassAsync();
            },
        };
        await using ScriptedTransport transport = new(connection) { UnknownMessageBehavior = TransportErrorBehavior.Collect };
        await transport.ConnectAsync(Url, TestToken);
        await DeliverAndWaitUntilCapturedAsync(connection, transport, UnknownJson);
        using CancellationTokenSource callerTokenSource = new();
        Task canceledStop = transport.DisconnectAsync(callerTokenSource.Token);
        await stop.Reached;
        Task secondStop = transport.DisconnectAsync(TestToken);
        Task thirdStop = transport.DisconnectAsync(TestToken);

        callerTokenSource.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => WithinBoundAsync(canceledStop));
        Assert.False(stopToken.IsCancellationRequested);
        Assert.False(secondStop.IsCompleted);
        stop.Open();

        // The first one still waiting throws the errors, and no other.
        Assert.Single((await Assert.ThrowsAsync<AggregateException>(() => WithinBoundAsync(secondStop))).InnerExceptions);
        await WithinBoundAsync(thirdStop);
    }

    [Theory]
    [Trait("Rule", "T-31")]
    [Trait("Rule", "T-32")]
    [InlineData(Operation.Stop, true)]
    [InlineData(Operation.Dispose, false)]
    public async Task TestErrorsOfALostSessionAreHeldForTheFirstToFollow(Operation follower, bool isThrown)
    {
        ScriptedConnection connection = new();
        await using ScriptedTransport transport = new(connection) { UnknownMessageBehavior = TransportErrorBehavior.Collect };
        EndRecorder ends = new(transport);
        LogRecorder warnings = new(transport.OnLogMessage, entry => entry.Level == WebDriverBiDiLogLevel.Warn);
        await transport.ConnectAsync(Url, TestToken);
        await DeliverAndWaitUntilCapturedAsync(connection, transport, UnknownJson);
        await connection.ReportRemoteDisconnectAsync();
        await ends.WaitAsync(isLoss: true);

        Exception? exception = await WithinBoundAsync(PerformAsync(transport, connection, follower));
        Exception? laterException = await WithinBoundAsync(PerformAsync(transport, connection, Operation.Stop));

        Assert.Equal(isThrown, exception is AggregateException);
        Assert.Null(laterException);
        await warnings.FlushAsync(connection.RaiseLogMessageEventAsync, TestToken);
        Assert.Equal(isThrown ? 0 : 1, warnings.Count(IsReportOfUnthrownErrors));
    }

    [Fact]
    [Trait("Rule", "T-32")]
    public async Task TestErrorsAreLoggedIfOnlyACanceledStopWaitedForThem()
    {
        Gate stop = new();
        ScriptedConnection connection = new() { OnStop = _ => stop.PassAsync() };
        await using ScriptedTransport transport = new(connection) { UnknownMessageBehavior = TransportErrorBehavior.Collect };
        EndRecorder ends = new(transport);
        LogRecorder warnings = new(transport.OnLogMessage, IsReportOfUnthrownErrors);
        await transport.ConnectAsync(Url, TestToken);
        await DeliverAndWaitUntilCapturedAsync(connection, transport, UnknownJson);
        using CancellationTokenSource callerTokenSource = new();
        Task canceledStop = transport.DisconnectAsync(callerTokenSource.Token);
        await stop.Reached;
        callerTokenSource.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => WithinBoundAsync(canceledStop));
        stop.Open();
        await ends.WaitAsync(isLoss: false);

        await transport.DisconnectAsync(TestToken);

        await warnings.WaitForAsync(entry => entry.Message.Contains("unknown message"), TestToken);
        Assert.Single(warnings);
    }

    [Fact]
    [Trait("Rule", "T-33")]
    [Trait("Rule", "T-34")]
    public async Task TestEveryCommandThrowsATerminateErrorUntilDisposal()
    {
        ScriptedConnection connection = new();
        ScriptedTransport transport = new(connection) { UnknownMessageBehavior = TransportErrorBehavior.Terminate };
        LogRecorder warnings = new(transport.OnLogMessage, entry => entry.Level == WebDriverBiDiLogLevel.Warn);
        await transport.ConnectAsync(Url, TestToken);
        await DeliverAndWaitUntilCapturedAsync(connection, transport, UnknownJson);

        for (int i = 0; i < 2; i++)
        {
            Exception? exception = await WithinBoundAsync(PerformAsync(transport, connection, Operation.Send));
            Assert.Contains("unknown message", Assert.IsType<WebDriverBiDiException>(exception).InnerException?.Message);
            Assert.Equal(TransportState.Disconnected, transport.State);
        }

        // A command has thrown it, so neither of these reports it.
        await transport.DisconnectAsync(TestToken);
        await transport.DisposeAsync();
        await warnings.FlushAsync(connection.RaiseLogMessageEventAsync, TestToken);
        Assert.Empty(warnings);
        Assert.IsType<ObjectDisposedException>(await PerformAsync(transport, connection, Operation.Send));
        Assert.DoesNotContain("SendConnectionDataAsync", connection.Calls);
    }

    [Theory]
    [Trait("Rule", "T-34")]
    [InlineData(Operation.Stop)]
    [InlineData(Operation.Dispose)]
    public async Task TestAnEndBeforeAnyCommandReportsATerminateError(Operation operation)
    {
        ScriptedConnection connection = new();
        await using ScriptedTransport transport = new(connection) { UnknownMessageBehavior = TransportErrorBehavior.Terminate };
        LogRecorder warnings = new(transport.OnLogMessage, IsReportOfUnthrownErrors);
        await transport.ConnectAsync(Url, TestToken);
        await DeliverAndWaitUntilCapturedAsync(connection, transport, UnknownJson);

        Exception? exception = await WithinBoundAsync(PerformAsync(transport, connection, operation));
        Exception? laterException = await WithinBoundAsync(PerformAsync(transport, connection, Operation.Stop));

        Assert.Equal(operation == Operation.Stop, exception is WebDriverBiDiException);
        Assert.Null(laterException);
        await warnings.FlushAsync(connection.RaiseLogMessageEventAsync, TestToken);
        Assert.Equal(operation == Operation.Stop ? 0 : 1, warnings.Count());
    }

    [Fact]
    [Trait("Rule", "T-31")]
    [Trait("Rule", "T-34")]
    public async Task TestAStopThrowsCollectedAndTerminateErrorsTogether()
    {
        ScriptedConnection connection = new();
        await using ScriptedTransport transport = new(connection)
        {
            UnknownMessageBehavior = TransportErrorBehavior.Terminate,
            ProtocolErrorBehavior = TransportErrorBehavior.Collect,
        };
        transport.RegisterEventMessage<TestEventArgs>("protocol.event");
        await transport.ConnectAsync(Url, TestToken);
        await DeliverAndWaitUntilCapturedAsync(connection, transport, UnknownJson);
        await DeliverAndWaitUntilCapturedAsync(connection, transport, """{ "type": "event", "method": "protocol.event", "params": {} }""");

        AggregateException exception = await Assert.ThrowsAsync<AggregateException>(() => WithinBoundAsync(transport.DisconnectAsync(TestToken)));

        Assert.Equal(2, exception.InnerExceptions.Count);
    }

    [Fact]
    [Trait("Rule", "T-33")]
    public async Task TestACommandThatTimesOutAsATerminatedSessionEndsThrowsTheError()
    {
        Gate stop = new();
        TestTimeProvider timeProvider = new();
        ScriptedConnection connection = new() { OnStop = _ => stop.PassAsync() };
        ScriptedTransport transport = new(connection, timeProvider) { UnknownMessageBehavior = TransportErrorBehavior.Terminate };
        BiDiDriver driver = new(TimeSpan.FromSeconds(1), transport);
        await driver.StartAsync(Url, TestToken);
        await DeliverAndWaitUntilCapturedAsync(connection, transport, UnknownJson);

        Task<TestCommandResult> commandTask = driver.ExecuteCommandAsync(new TestCommandParameters("module.command"), cancellationToken: TestToken);
        await stop.Reached;
        await timeProvider.AdvanceUntilCompletedAsync(commandTask, TimeSpan.FromSeconds(1), TestToken);

        WebDriverBiDiException exception = await Assert.ThrowsAsync<WebDriverBiDiException>(() => commandTask);
        Assert.Contains("unknown message", exception.InnerException?.Message);
        stop.Open();
        await WithinBoundAsync(driver.DisposeAsync().AsTask());
    }

    [Theory]
    [Trait("Rule", "T-36")]
    [InlineData(Operation.Stop)]
    [InlineData(Operation.Dispose)]
    public async Task TestACommandWhoseSessionEndsWhileItIsSerializedIsNotSent(Operation operation)
    {
        Task<Exception?>? endTask = null;
        ScriptedConnection connection = new();
        ScriptedTransport transport = new(connection);
        transport.OnSerialize = () => endTask = PerformAsync(transport, connection, operation);
        await transport.ConnectAsync(Url, TestToken);

        Exception? exception = await PerformAsync(transport, connection, Operation.Send);

        Assert.IsType(operation == Operation.Dispose ? typeof(ObjectDisposedException) : typeof(WebDriverBiDiConnectionException), exception);
        Assert.NotNull(endTask);
        await WithinBoundAsync(endTask);
        Assert.DoesNotContain("SendConnectionDataAsync", connection.Calls);
        await transport.DisposeAsync();
    }

    [Fact]
    [Trait("Rule", "T-37")]
    [Trait("Rule", "T-51")]
    public async Task TestACommandThatCannotBeSerializedFailsAlone()
    {
        ScriptedConnection connection = new();
        await using ScriptedTransport transport = new(connection) { OnSerialize = () => throw new TimeZoneNotFoundException("Simulated failure") };
        await transport.ConnectAsync(Url, TestToken);

        Assert.IsType<TimeZoneNotFoundException>(await PerformAsync(transport, connection, Operation.Send));

        Assert.DoesNotContain("SendConnectionDataAsync", connection.Calls);
        Assert.Equal(0, transport.PendingCommandCount);
        transport.OnSerialize = null;
        Assert.Null(await PerformAsync(transport, connection, Operation.Send));
        Assert.Equal(TransportState.Connected, transport.State);
    }

    [Theory]
    [Trait("Rule", "T-40")]
    [InlineData(Operation.Stop, "The session was stopped")]
    [InlineData(Operation.Dispose, "The session was ended by disposal")]
    [InlineData(Operation.RemoteDisconnect, "Remote end closed the connection")]
    [InlineData(Operation.ConnectionError, "Unexpected connection error: Simulated loss")]
    public async Task TestACommandSaysHowTheSessionEndedIt(Operation operation, string expectedCause)
    {
        // One command has no reply. The other's is behind a message whose handler does not return in time.
        TestTimeProvider timeProvider = new();
        Gate handler = new();
        List<long> commandIds = [];
        ScriptedConnection connection = new();
        ScriptedTransport transport = new(connection, timeProvider);
        connection.OnSend = (data, _) =>
        {
            commandIds.Add(commandIds.Count + 1);
            return Task.CompletedTask;
        };
        BiDiDriver driver = new(Timeout.InfiniteTimeSpan, transport);
        driver.OnUnknownMessageReceived.AddObserver(_ => handler.PassAsync());
        await driver.StartAsync(Url, TestToken);
        Task<TestCommandResult> answered = driver.ExecuteCommandAsync(new TestCommandParameters("module.answered"), cancellationToken: TestToken);
        Task<TestCommandResult> unanswered = driver.ExecuteCommandAsync(new TestCommandParameters("module.unanswered"), cancellationToken: TestToken);
        Assert.Equal(2, commandIds.Count);
        await DeliverAsync(connection, UnknownJson);
        await handler.Reached;
        await DeliverAsync(connection, """{ "type": "success", "id": 1, "result": { "value": "reply" } }""");

        Task<Exception?> endTask = PerformAsync(transport, connection, operation);
        Exception? unansweredException = await Record.ExceptionAsync(() => WithinBoundAsync(unanswered));
        Assert.False(answered.IsCompleted);
        await timeProvider.AdvanceUntilCompletedAsync(answered, transport.ShutdownTimeout, TestToken);
        Exception? answeredException = await Record.ExceptionAsync(() => answered);

        bool isLoss = operation is Operation.RemoteDisconnect or Operation.ConnectionError;
        Assert.IsType(isLoss ? typeof(WebDriverBiDiConnectionException) : typeof(WebDriverBiDiException), unansweredException);
        Assert.IsType(isLoss ? typeof(WebDriverBiDiConnectionException) : typeof(WebDriverBiDiException), answeredException);
        Assert.Equal($"{expectedCause}; command module.unanswered with id 2 ended before its reply was received", unansweredException.Message);
        Assert.Equal($"{expectedCause}; command module.answered with id 1 ended after its reply was received, but before that was processed", answeredException.Message);
        handler.Open();
        await WithinBoundAsync(endTask);
        await timeProvider.AdvanceUntilCompletedAsync(driver.DisposeAsync().AsTask(), transport.ShutdownTimeout, TestToken);
    }

    [Fact]
    [Trait("Rule", "T-26")]
    public async Task TestAHandlerThatWaitsForACommandGoesOnWhenTheSessionEnds()
    {
        // The clock does not advance, so a stop that waited for its time limit would not return.
        ScriptedConnection connection = new();
        ScriptedTransport transport = new(connection, new TestTimeProvider());
        await using BiDiDriver driver = new(Timeout.InfiniteTimeSpan, transport);
        TaskCompletionSource<Exception?> handled = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource sent = new(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.OnSend = (_, _) =>
        {
            sent.TrySetResult();
            return Task.CompletedTask;
        };
        driver.OnUnknownMessageReceived.AddObserver(async _ => handled.TrySetResult(await Record.ExceptionAsync(() => driver.ExecuteCommandAsync(new TestCommandParameters("module.command"), cancellationToken: TestToken))));
        await driver.StartAsync(Url, TestToken);
        await DeliverAsync(connection, UnknownJson);
        await WithinBoundAsync(sent.Task);

        // The reply is received, but is behind the message whose handler waits for it.
        await DeliverAsync(connection, """{ "type": "error", "id": 99, "error": "unknown error", "message": "message" }""");
        await WithinBoundAsync(driver.StopAsync(TestToken));

        Assert.IsType<WebDriverBiDiException>(await WithinBoundAsync(handled.Task));
    }

    [Theory]
    [Trait("Rule", "T-29")]
    [Trait("Rule", "T-30")]
    [Trait("Rule", "T-43")]
    [Trait("Rule", "T-48")]
    [InlineData("transport")]
    [InlineData("module")]
    [InlineData("driver")]
    public async Task TestNothingIsProcessedOnceTheTimeForItIsUp(string blockedEvent)
    {
        TestTimeProvider timeProvider = new();
        Gate handler = new();
        Gate returned = new();
        List<string> called = [];
        ScriptedConnection connection = new();
        ScriptedTransport transport = new(connection, timeProvider);
        LogRecorder warnings = new(transport.OnLogMessage, entry => entry.Level == WebDriverBiDiLogLevel.Warn);

        // The driver observes the transport too, so this comes before its own observers.
        transport.OnEventReceived.AddObserver(_ => EnterAsync("transport"));
        BiDiDriver driver = new(TestTimeouts.SafetyBound, transport);
        TestProtocolModule module = new(driver);
        driver.RegisterModule(module);

        // Each event has an observer that can block, and one after it.
        transport.OnEventReceived.AddObserver(_ => called.Add("transport after"));
        module.OnEventInvoked.AddObserver(_ => EnterAsync("module"));
        module.OnEventInvoked.AddObserver(_ => called.Add("module after"));
        driver.OnEventReceived.AddObserver(_ => EnterAsync("driver"));
        driver.OnEventReceived.AddObserver(_ => called.Add("driver after"));
        await driver.StartAsync(Url, TestToken);
        TrackingMemoryOwner handledMessage = await DeliverAsync(connection, EventJson);
        await handler.Reached;
        TrackingMemoryOwner[] queuedMessages = [await DeliverAsync(connection, EventJson), await DeliverAsync(connection, EventJson)];

        Task stopTask = driver.StopAsync(TestToken);
        await timeProvider.AdvanceUntilCompletedAsync(stopTask, transport.ShutdownTimeout, TestToken);
        await stopTask;
        Assert.All(queuedMessages, message => Assert.True(message.IsDisposed));
        Assert.False(handledMessage.IsDisposed);
        Assert.Equal(0, transport.ReleaseCount);
        transport.OnRelease = () => returned.PassAsync();
        handler.Open();
        await returned.Reached;
        returned.Open();

        string[] allCalls = ["transport", "module", "module after", "driver", "driver after", "transport after"];
        Assert.Equal(allCalls.Take(Array.IndexOf(allCalls, blockedEvent) + 1), called);
        Assert.True(handledMessage.IsDisposed);
        await warnings.FlushAsync(connection.RaiseLogMessageEventAsync, TestToken);
        Assert.Contains(warnings, entry => entry.Message.StartsWith("Timed out waiting for message processing to complete", StringComparison.Ordinal));
        Assert.Contains("Discarded 2 message(s) received but not processed when the session ended", warnings.Messages);
        await driver.DisposeAsync();

        Task EnterAsync(string name)
        {
            called.Add(name);
            return name == blockedEvent ? handler.PassAsync() : Task.CompletedTask;
        }
    }

    [Fact]
    [Trait("Rule", "T-29")]
    public async Task TestALateReplyThatIsDiscardedIsLoggedAtDebugLevel()
    {
        TestTimeProvider timeProvider = new();
        Gate handler = new();
        ScriptedConnection connection = new();
        await using ScriptedTransport transport = new(connection, timeProvider) { LogLevel = WebDriverBiDiLogLevel.Debug };
        transport.OnUnknownMessageReceived.AddObserver(_ => handler.PassAsync());
        LogRecorder logs = new(transport.OnLogMessage);
        await transport.ConnectAsync(Url, TestToken);
        Command command = await transport.SendCommandAsync(new TestCommandParameters("module.command"), TestToken);
        transport.CancelCommand(command);
        await DeliverAsync(connection, UnknownJson);
        await handler.Reached;
        TrackingMemoryOwner reply = await DeliverAsync(connection, $$"""{ "type": "success", "id": {{command.CommandId}}, "result": { "value": "late" } }""");

        Task stopTask = transport.DisconnectAsync(TestToken);
        await timeProvider.AdvanceUntilCompletedAsync(stopTask, transport.ShutdownTimeout, TestToken);
        await stopTask;

        await logs.FlushAsync(connection.RaiseLogMessageEventAsync, TestToken);
        Assert.True(reply.IsDisposed);
        Assert.Equal(WebDriverBiDiLogLevel.Debug, Assert.Single(logs, entry => entry.Message.StartsWith("Discarding late response", StringComparison.Ordinal)).Level);
        Assert.DoesNotContain(logs, entry => entry.Message.StartsWith("Discarded", StringComparison.Ordinal));
        handler.Open();
    }

    [Fact]
    [Trait("Rule", "T-28")]
    [Trait("Rule", "T-51")]
    public async Task TestAMessageThatCannotBeCreatedIsAProtocolError()
    {
        ScriptedConnection connection = new();
        await using ScriptedTransport transport = new(connection)
        {
            OnCreateMessage = () => throw new InvalidOperationException("Simulated failure"),
            ProtocolErrorBehavior = TransportErrorBehavior.Collect,
            UnknownMessageBehavior = TransportErrorBehavior.Collect,
        };
        await transport.ConnectAsync(Url, TestToken);

        TrackingMemoryOwner failed = await DeliverAsync(connection, UnknownJson);
        Assert.True(failed.IsDisposed);
        transport.OnCreateMessage = null;
        await DeliverAsync(connection, UnknownJson);

        AggregateException exception = await Assert.ThrowsAsync<AggregateException>(() => WithinBoundAsync(transport.DisconnectAsync(TestToken)));
        Assert.Equal(2, exception.InnerExceptions.Count);
        Assert.Equal("Simulated failure", exception.InnerExceptions[0].Message);
        Assert.Contains("unknown message", exception.InnerExceptions[1].Message);
    }

    [Fact]
    [Trait("Rule", "T-28")]
    [Trait("Rule", "T-51")]
    public async Task TestAReplyThatAnOverrideFailsToProcessFailsItsCommandOnly()
    {
        bool isFailing = true;
        ScriptedConnection connection = new();
        await using ScriptedTransport transport = new(connection)
        {
            OnProcess = _ => isFailing ? throw new InvalidOperationException("Simulated failure") : Task.CompletedTask,
        };
        await transport.ConnectAsync(Url, TestToken);
        Command failed = await transport.SendCommandAsync(new TestCommandParameters("module.command"), TestToken);
        Command succeeded = await transport.SendCommandAsync(new TestCommandParameters("module.command"), TestToken);

        TrackingMemoryOwner failedReply = await DeliverAsync(connection, $$"""{ "type": "success", "id": {{failed.CommandId}}, "result": { "value": "reply" } }""");
        Assert.True(await failed.WaitForCompletionAsync(TestTimeouts.SafetyBound, TestToken));
        isFailing = false;
        await DeliverAsync(connection, $$"""{ "type": "success", "id": {{succeeded.CommandId}}, "result": { "value": "reply" } }""");
        Assert.True(await succeeded.WaitForCompletionAsync(TestTimeouts.SafetyBound, TestToken));

        Assert.Equal("Simulated failure", Assert.IsType<WebDriverBiDiException>(failed.ThrownException).InnerException?.Message);
        Assert.True(succeeded.TryGetResult(out _));
        Assert.True(failedReply.IsDisposed);
    }

    [Fact]
    [Trait("Rule", "T-35")]
    public async Task TestACommandCanceledAsItsReplyIsReadStaysCanceled()
    {
        ScriptedConnection connection = new();
        await using ScriptedTransport transport = new(connection);
        LogRecorder warnings = new(transport.OnLogMessage, entry => entry.Level == WebDriverBiDiLogLevel.Warn);
        await transport.ConnectAsync(Url, TestToken);
        Command command = await transport.SendCommandAsync(new HookedResultCommandParameters(), TestToken);
        string key = HookedResult.AddHook(() => transport.CancelCommand(command));

        await DeliverAsync(connection, $$"""{ "type": "success", "id": {{command.CommandId}}, "result": { "value": "{{key}}" } }""");
        await transport.DisconnectAsync(TestToken);

        Assert.True(command.IsCanceled);
        Assert.False(command.TryGetResult(out _));
        Assert.Empty(warnings);
    }

    [Theory]
    [Trait("Rule", "T-13")]
    [Trait("Rule", "T-22")]
    [Trait("Rule", "T-51")]
    [InlineData(Operation.Stop)]
    [InlineData(Operation.Dispose)]
    [InlineData(Operation.RemoteDisconnect)]
    public async Task TestAFailureInAStepDoesNotSkipTheStepsAfterIt(Operation operation)
    {
        Gate handler = new();
        ScriptedConnection connection = new()
        {
            OnStop = _ => throw new InvalidOperationException("stop failure"),
            OnRelease = () => throw new InvalidOperationException("connection release failure"),
        };
        ScriptedTransport transport = new(connection)
        {
            CommandFactory = (id, parameters) => new UnendableCommand(id, parameters),
            OnRelease = () => throw new InvalidOperationException("transport release failure"),
        };
        EndRecorder ends = new(transport);
        LogRecorder warnings = new(transport.OnLogMessage, entry => entry.Level == WebDriverBiDiLogLevel.Warn);
        transport.OnUnknownMessageReceived.AddObserver(_ => handler.PassAsync());
        await transport.ConnectAsync(Url, TestToken);
        await transport.SendCommandAsync(new TestCommandParameters("module.command"), TestToken);
        await transport.SendCommandAsync(new TestCommandParameters("module.command"), TestToken);
        await DeliverAsync(connection, UnknownJson);
        await handler.Reached;

        Task<Exception?> endTask = PerformAsync(transport, connection, operation);
        handler.Open();
        Assert.Null(await WithinBoundAsync(endTask));
        await ends.WaitAsync(operation == Operation.RemoteDisconnect);
        await transport.DisposeAsync();

        await warnings.FlushAsync(connection.RaiseLogMessageEventAsync, TestToken);
        Assert.Equal(2, warnings.Count(entry => entry.Message.EndsWith("command end failure", StringComparison.Ordinal)));
        Assert.Single(warnings, entry => entry.Message.EndsWith(": stop failure", StringComparison.Ordinal));
        Assert.Single(warnings, entry => entry.Message.EndsWith(": connection release failure", StringComparison.Ordinal));
        Assert.Single(warnings, entry => entry.Message.EndsWith(": transport release failure", StringComparison.Ordinal));
        Assert.Equal(0, transport.PendingCommandCount);
        Assert.Equal(TransportState.Disconnected, transport.State);
    }

    [Fact]
    [Trait("Rule", "T-13")]
    [Trait("Rule", "T-41")]
    [Trait("Rule", "T-46")]
    [Trait("Rule", "T-48")]
    public async Task TestTheSessionEndsThoughNothingThatItWaitsForReturns()
    {
        TestTimeProvider timeProvider = new();
        Gate stuck = new();
        Gate creating = new();
        ScriptedConnection connection = new(timeProvider)
        {
            OnReceive = _ => stuck.PassAsync(),
            OnStop = _ => stuck.PassAsync(),
            OnRelease = () => stuck.PassAsync(),
        };
        ScriptedTransport transport = new(connection, timeProvider);
        LogRecorder warnings = new(transport.OnLogMessage, entry => entry.Level == WebDriverBiDiLogLevel.Warn);
        EndRecorder ends = new(transport);
        transport.OnUnknownMessageReceived.AddObserver(_ => stuck.PassAsync());
        transport.OnLogMessage.AddObserver(entry => entry.Message == "Transport disconnected" ? stuck.PassAsync() : Task.CompletedTask);
        transport.OnDisconnected.AddObserver(_ => stuck.PassAsync(isThreadBlocked: true));
        await transport.ConnectAsync(Url, TestToken);
        Command command = await transport.SendCommandAsync(new TestCommandParameters("module.command"), TestToken);
        await DeliverAsync(connection, UnknownJson);
        await stuck.Reached;

        // This message is still being delivered when the connection is given up.
        transport.OnCreateMessage = () => creating.PassAsync(isThreadBlocked: true);
        TrackingMemoryOwner late = new(Encoding.UTF8.GetBytes(UnknownJson));
        Task lateDelivery = Task.Run(() => connection.DeliverAsync(late, late.Length), TestToken);
        await creating.Reached;

        Task stopTask = transport.DisconnectAsync(TestToken);
        await timeProvider.AdvanceUntilCompletedAsync(stopTask, TimeSpan.FromSeconds(10), TestToken);
        await stopTask;
        await ends.WaitAsync(isLoss: false);

        Assert.True(command.IsCanceled);
        Assert.Equal(TransportState.Disconnected, transport.State);
        creating.Open();
        await WithinBoundAsync(lateDelivery);
        Assert.True(late.IsDisposed);
        stuck.Open();
        await warnings.FlushAsync(connection.RaiseLogMessageEventAsync, TestToken);
        Assert.Contains(warnings, entry => entry.Message.Contains("StopConnectionAsync was given up"));
        Assert.Contains(warnings, entry => entry.Message.Contains("ReceiveDataAsync was given up"));
        Assert.Contains(warnings, entry => entry.Message.StartsWith("Timed out waiting for message processing", StringComparison.Ordinal));
        Assert.Contains(warnings, entry => entry.Message.StartsWith("Timed out waiting for log messages", StringComparison.Ordinal));
        Assert.Contains("Discarded 1 message(s) received but not processed when the session ended", warnings.Messages);
    }

    [Fact]
    [Trait("Rule", "T-47")]
    public async Task TestEveryStepRunsWithoutAnyTimeToWait()
    {
        Gate handler = new();
        Gate released = new();
        ScriptedConnection connection = new(new TestTimeProvider()) { ShutdownTimeout = TimeSpan.Zero };
        ScriptedTransport transport = new(connection, new TestTimeProvider())
        {
            ShutdownTimeout = TimeSpan.Zero,
            OnRelease = () => released.PassAsync(),
        };
        EndRecorder ends = new(transport);
        transport.OnUnknownMessageReceived.AddObserver(_ => handler.PassAsync());
        await transport.ConnectAsync(Url, TestToken);
        Command command = await transport.SendCommandAsync(new TestCommandParameters("module.command"), TestToken);
        await DeliverAsync(connection, UnknownJson);
        await handler.Reached;
        TrackingMemoryOwner queued = await DeliverAsync(connection, UnknownJson);

        await WithinBoundAsync(transport.DisconnectAsync(TestToken));
        await ends.WaitAsync(isLoss: false);

        Assert.True(command.IsCanceled);
        Assert.True(queued.IsDisposed);
        Assert.False(connection.IsActive);
        handler.Open();
        await released.Reached;
        released.Open();
        await WithinBoundAsync(connection.Released);
    }

    [Theory]
    [Trait("Rule", "T-15")]
    [Trait("Rule", "T-48")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TestAStuckReleaseIsGivenUpAndLogged(bool isConnected)
    {
        TestTimeProvider timeProvider = new();
        Gate release = new();
        ScriptedConnection connection = new();
        ScriptedTransport transport = new(connection, timeProvider) { OnRelease = () => release.PassAsync(isThreadBlocked: true) };
        LogRecorder warnings = new(transport.OnLogMessage, entry => entry.Level == WebDriverBiDiLogLevel.Warn);
        if (isConnected)
        {
            await transport.ConnectAsync(Url, TestToken);
        }

        Task stopTask = transport.DisconnectAsync(TestToken);
        await release.Reached;
        await timeProvider.AdvanceUntilCompletedAsync(stopTask, transport.ShutdownTimeout, TestToken);
        await stopTask;

        await warnings.WaitForAsync("Timed out waiting for DisposeAsyncCore to complete when the session ended; it was left to finish", TestToken);
        release.Open();
        await transport.DisposeAsync();
        Assert.Equal(1, transport.ReleaseCount);
    }

    [Theory]
    [Trait("Rule", "T-23")]
    [Trait("Rule", "T-24")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TestNothingWaitsForTheHandlersOfTheEndEvents(bool isThreadBlocked)
    {
        // The clock does not advance, so a wait for a handler would not end.
        Gate handler = new();
        ScriptedConnection connection = new();
        await using ScriptedTransport transport = new(connection, new TestTimeProvider());
        transport.OnDisconnected.AddObserver(_ => handler.PassAsync(isThreadBlocked));
        transport.OnConnectionLost.AddObserver(_ => handler.PassAsync(isThreadBlocked));
        EndRecorder ends = new(transport);
        await transport.ConnectAsync(Url, TestToken);

        await connection.ReportRemoteDisconnectAsync();
        await ends.WaitAsync(isLoss: true);
        await WithinBoundAsync(transport.DisconnectAsync(TestToken));

        Assert.Equal(["ConnectionLost", "lost"], ends.Recorded.Order());
        handler.Open();
    }

    [Theory]
    [Trait("Rule", "T-24")]
    [InlineData(Operation.Stop)]
    [InlineData(Operation.Dispose)]
    public async Task TestAHandlerOfAnEndEventCanEndTheTransportAndStartAnotherDriver(Operation operation)
    {
        ScriptedConnection connection = new();
        ScriptedTransport transport = new(connection, new TestTimeProvider());
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, transport);
        await using BiDiDriver nextDriver = new(TestTimeouts.SafetyBound, new ScriptedTransport(new ScriptedConnection()));
        TaskCompletionSource<Exception?> handled = new(TaskCreationOptions.RunContinuationsAsynchronously);
        driver.OnTransportDisconnected.AddObserver(async e => handled.TrySetResult(await Record.ExceptionAsync(async () =>
        {
            Assert.Equal(TransportDisconnectReason.ConnectionLost, e.Reason);
            Assert.False(driver.IsStarted);
            await (operation == Operation.Stop ? driver.StopAsync(TestToken) : driver.DisposeAsync().AsTask());
            await nextDriver.StartAsync(Url, TestToken);
        })));
        await driver.StartAsync(Url, TestToken);

        await connection.ReportRemoteDisconnectAsync();

        Assert.Null(await WithinBoundAsync(handled.Task));
        Assert.True(nextDriver.IsStarted);
    }

    [Theory]
    [Trait("Rule", "E-20")]
    [Trait("Rule", "T-24")]
    [Trait("Rule", "T-32")]
    [InlineData(TransportErrorBehavior.Collect)]
    [InlineData(TransportErrorBehavior.Terminate)]
    public async Task TestAHandlerThatFailsAfterTheSessionIsOverIsOnlyLogged(TransportErrorBehavior behavior)
    {
        TestTimeProvider timeProvider = new();
        Gate handler = new();
        ScriptedConnection connection = new();
        ScriptedTransport transport = new(connection, timeProvider) { EventHandlerExceptionBehavior = behavior };
        List<string> raised = [];
        transport.OnEventHandlerErrorOccurred.AddObserver(e => raised.Add(e.ErrorInfo.Exception.Message));
        LogRecorder warnings = new(transport.OnLogMessage, entry => entry.Level == WebDriverBiDiLogLevel.Warn);
        transport.OnDisconnected.AddObserver(_ => throw new InvalidOperationException("end handler failure"));
        transport.OnUnknownMessageReceived.AddObserver(async _ =>
        {
            await handler.PassAsync();
            throw new InvalidOperationException("message handler failure");
        });
        await transport.ConnectAsync(Url, TestToken);
        await DeliverAsync(connection, UnknownJson);
        await handler.Reached;
        Task stopTask = transport.DisconnectAsync(TestToken);
        await timeProvider.AdvanceUntilCompletedAsync(stopTask, transport.ShutdownTimeout, TestToken);
        await stopTask;
        handler.Open();

        await warnings.WaitForAsync(entry => entry.Message.Contains("after the session had ended (event: transport.disconnected") && entry.Message.EndsWith("end handler failure", StringComparison.Ordinal), TestToken);
        await warnings.WaitForAsync(entry => entry.Message.Contains("after the session had ended (event: transport.unknownMessageReceived") && entry.Message.EndsWith("message handler failure", StringComparison.Ordinal), TestToken);

        await transport.DisconnectAsync(TestToken);
        Assert.IsType<WebDriverBiDiConnectionException>(await PerformAsync(transport, connection, Operation.Send));
        Assert.Equal(["end handler failure", "message handler failure"], raised.Order());
        await transport.DisposeAsync();
    }

    [Fact]
    [Trait("Rule", "T-25")]
    [Trait("Rule", "T-27")]
    public async Task TestReceivingDoesNotWaitForTheHandlersThatMessagesWaitFor()
    {
        Gate handler = new();
        List<string> received = [];
        ScriptedConnection connection = new();
        await using ScriptedTransport transport = new(connection);
        transport.OnUnknownMessageReceived.AddObserver(async e =>
        {
            await handler.PassAsync();
            received.Add(e.Message);
        });
        await transport.ConnectAsync(Url, TestToken);
        string[] messages = [.. Enumerable.Range(0, 5).Select(i => $$"""{ "number": {{i}} }""")];

        foreach (string message in messages)
        {
            Assert.True(connection.DeliverAsync(new TrackingMemoryOwner(Encoding.UTF8.GetBytes(message)), message.Length).IsCompletedSuccessfully);
        }

        await handler.Reached;
        Assert.Equal(4, transport.IncomingQueueDepth);
        Assert.Empty(received);
        handler.Open();
        await transport.DisconnectAsync(TestToken);
        Assert.Equal(messages, received);
    }

    [Fact]
    [Trait("Rule", "T-17")]
    public async Task TestASecondDisposalOfTheDriverWaitsForTheFirst()
    {
        Gate stop = new();
        ScriptedConnection connection = new() { OnStop = _ => stop.PassAsync() };
        BiDiDriver driver = new(TestTimeouts.SafetyBound, new ScriptedTransport(connection));
        await driver.StartAsync(Url, TestToken);
        Task first = driver.DisposeAsync().AsTask();
        await stop.Reached;

        Task second = driver.DisposeAsync().AsTask();

        Assert.False(second.IsCompleted);
        stop.Open();
        await WithinBoundAsync(first);
        await WithinBoundAsync(second);
    }

    [Fact]
    [Trait("Rule", "T-41")]
    [Trait("Rule", "T-45")]
    public void TestDefaultTimeLimits()
    {
        ScriptedConnection connection = new();
        ScriptedTransport transport = new(connection);

        Assert.Equal(TimeSpan.FromSeconds(10), connection.StartupTimeout);
        Assert.Equal(TimeSpan.FromSeconds(10), connection.ShutdownTimeout);
        Assert.Equal(TimeSpan.FromSeconds(60), connection.DataTimeout);
        Assert.Equal(TimeSpan.FromSeconds(10), transport.ShutdownTimeout);
    }

    private static bool IsReportOfUnthrownErrors(LogMessageEventArgs entry) => entry.Message.StartsWith("Errors of the session that no disconnect has thrown", StringComparison.Ordinal);

    private static Task WithinBoundAsync(Task task) => task.WaitAsync(TestTimeouts.SafetyBound, TestToken);

    private static Task<T> WithinBoundAsync<T>(Task<T> task) => task.WaitAsync(TestTimeouts.SafetyBound, TestToken);

    private static async Task<TrackingMemoryOwner> DeliverAsync(ScriptedConnection connection, string json)
    {
        TrackingMemoryOwner owner = new(Encoding.UTF8.GetBytes(json));
        await connection.DeliverAsync(owner, owner.Length);
        return owner;
    }

    private static async Task DeliverAndWaitUntilCapturedAsync(ScriptedConnection connection, ScriptedTransport transport, string json)
    {
        TaskCompletionSource captured = new(TaskCreationOptions.RunContinuationsAsynchronously);
        transport.OnCaptured = () => captured.TrySetResult();
        await DeliverAsync(connection, json);
        await WithinBoundAsync(captured.Task);
    }

    // Returns the exception of the operation, if it failed.
    private static Task<Exception?> PerformAsync(Transport transport, ScriptedConnection connection, Operation operation)
    {
        return Record.ExceptionAsync(async () =>
        {
            switch (operation)
            {
                case Operation.Start:
                    await transport.ConnectAsync(Url, TestToken);
                    break;
                case Operation.Send:
                case Operation.Terminate:
                    await transport.SendCommandAsync(new TestCommandParameters("module.command"), TestToken);
                    break;
                case Operation.Stop:
                    await transport.DisconnectAsync(TestToken);
                    break;
                case Operation.CanceledStop:
                    using (CancellationTokenSource callerTokenSource = new())
                    {
                        Task stopTask = transport.DisconnectAsync(callerTokenSource.Token);
                        callerTokenSource.Cancel();
                        await stopTask;
                    }

                    break;
                case Operation.Dispose:
                    await transport.DisposeAsync();
                    break;
                case Operation.RemoteDisconnect:
                    await connection.ReportRemoteDisconnectAsync();
                    break;
                case Operation.ConnectionError:
                    await connection.ReportErrorAsync(new IOException("Simulated loss"));
                    break;
                default:
                    await connection.StopAsync(TestToken);
                    break;
            }
        }).AsTask();
    }

    private sealed class HookedResultCommandParameters : CommandParameters<HookedResult>
    {
        public override string MethodName => "module.command";
    }

    private sealed class UnendableCommand(long commandId, CommandParameters parameters) : Command(commandId, parameters)
    {
        public override bool Cancel() => throw new InvalidOperationException("command end failure");

        public override bool SetException(Exception exception) => throw new InvalidOperationException("command end failure");
    }

    /// <summary>
    /// Records the end events of a transport. Nothing waits for their handlers, so these can record them in either order.
    /// </summary>
    private sealed class EndRecorder
    {
        private readonly object recordLock = new();
        private readonly List<string> recorded = [];
        private readonly TaskCompletionSource disconnected = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource lost = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public EndRecorder(Transport transport)
        {
            transport.OnDisconnected.AddObserver(e => this.Record(e.Reason.ToString(), this.disconnected));
            transport.OnConnectionLost.AddObserver(_ => this.Record("lost", this.lost));
        }

        public List<string> Recorded
        {
            get
            {
                lock (this.recordLock)
                {
                    return [.. this.recorded];
                }
            }
        }

        public async Task WaitAsync(bool isLoss)
        {
            await WithinBoundAsync(this.disconnected.Task);
            if (isLoss)
            {
                await WithinBoundAsync(this.lost.Task);
            }
        }

        private void Record(string name, TaskCompletionSource source)
        {
            lock (this.recordLock)
            {
                this.recorded.Add(name);
            }

            source.TrySetResult();
        }
    }
}
