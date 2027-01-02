namespace WebDriverBiDi.Protocol;

using System.Text;
using WebDriverBiDi.TestUtilities;
using Xunit.Sdk;

/// <summary>
/// Tests of ending a session by stopping or disposing the transport, and of the time limits of doing so.
/// </summary>
public partial class TransportTests
{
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

    [Fact]
    public async Task TestSessionWithProcessedMessagesReportsNoDiscardedMessages()
    {
        // The drains of the connect and of the disposal must not accuse an ordinary session of losing messages.
        TestWebSocketConnection connection = new();
        TestTransport transport = new(connection);
        LogRecorder logs = new(transport.OnLogMessage);

        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        await connection.RaiseDataReceivedEventAsync("""{"type":"event","method":"protocol.event","params":{}}""");
        await transport.DisconnectAsync(TestContext.Current.CancellationToken);
        await transport.DisposeAsync();

        Assert.Equal(0, transport.IncomingQueueDepth);
        Assert.DoesNotContain(logs, log => log.Message.Contains("Discarded"));
    }

    [Fact]
    public async Task TestDisconnectWhenNotConnectedDoesNotThrow()
    {
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        await transport.DisconnectAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TestDisconnectWithMultipleConcurrentCallsOperatesCorrectly()
    {
        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection);

        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        Task task1 = transport.DisconnectAsync(TestContext.Current.CancellationToken);
        Task task2 = transport.DisconnectAsync(TestContext.Current.CancellationToken);
        await Task.WhenAll(task1, task2);

        Assert.Equal(1, connection.StopCallCount);
    }

    [Fact]
    public async Task TestDisconnectMultipleTimesAfterAlreadyDisconnectedHitsFastPath()
    {
        // This test verifies that calling disconnect on an already-disconnected transport
        // returns immediately via the fast-path check without acquiring the semaphore
        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection);

        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        // First disconnect - this sets State to Disconnected
        await transport.DisconnectAsync(TestContext.Current.CancellationToken);

        // Verify the first disconnect executed fully
        Assert.Equal(1, connection.StopCallCount);

        // Second disconnect - should hit the fast-path check and return immediately
        await transport.DisconnectAsync(TestContext.Current.CancellationToken);

        // The fast-path check prevents the disconnect logic from executing
        Assert.Equal(1, connection.StopCallCount);

        // Third call for good measure
        await transport.DisconnectAsync(TestContext.Current.CancellationToken);
        Assert.Equal(1, connection.StopCallCount);
    }

    [Fact]
    public async Task TestTransportDisconnectWithPendingIncomingMessagesWillProcess()
    {
        string receivedName = string.Empty;
        object? receivedData = null;
        TaskCompletionSource taskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

        TaskCompletionSource processingReached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        TestTransport transport = new(connection)
        {
            MessageProcessingStarted = () => processingReached.TrySetResult(),
            MessageProcessingGate = () => gate.Task,
        };
        transport.RegisterEventMessage<TestEventArgs>("protocol.event");
        transport.OnEventReceived.AddObserver(e =>
        {
            receivedName = e.EventName;
            receivedData = e.EventData;
            taskCompletionSource.TrySetResult();
            return Task.CompletedTask;
        });
        string json = """
                      {
                        "type": "event",
                        "method": "protocol.event",
                        "params": {
                          "paramName": "paramValue"
                        }
                      }
                      """;
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        await connection.RaiseDataReceivedEventAsync(json);

        // The event is held inside the processing loop when the disconnect begins, so the disconnect
        // must process it before completing; releasing the gate afterwards lets that happen without
        // a timed delay.
        await processingReached.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Task disconnectTask = transport.DisconnectAsync(TestContext.Current.CancellationToken);
        gate.TrySetResult();
        await disconnectTask.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        await taskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.Equal("protocol.event", receivedName);
        Assert.IsType<TestEventArgs>(receivedData);

        TestEventArgs? convertedData = receivedData as TestEventArgs;
        Assert.NotNull(convertedData);
        Assert.Equal("paramValue", convertedData.ParamName);
    }

    [Fact]
    public async Task TestDisposeWaitsForDisconnectInProgress()
    {
        // Disposal joins the ending that the disconnect began, rather than tear the transport down under it.
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TaskCompletionSource disconnectHoldingLock = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource releaseDisconnect = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new() { StopStarted = HoldStop };
        TestTransport transport = new(connection);
        await transport.ConnectAsync("ws://localhost", cancellationToken);

        Task disconnectTask = Task.Run(() => transport.DisconnectAsync(cancellationToken), cancellationToken);
        await disconnectHoldingLock.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
        Assert.Equal(TransportState.Disconnecting, transport.State);

        Task disposeTask = transport.DisposeAsync().AsTask();
        Assert.False(disposeTask.IsCompleted);
        Assert.False(connection.Disposed);

        releaseDisconnect.SetResult();
        await disconnectTask;
        await disposeTask;
        Assert.True(connection.Disposed);

        Task HoldStop()
        {
            disconnectHoldingLock.SetResult();
            return releaseDisconnect.Task;
        }
    }

    [Fact]
    public async Task TestDataReceivedAfterDisconnectIsDisposedAndNotQueued()
    {
        // DisconnectAsync completes the incoming message channel's writer. A connection whose
        // receive loop outlives StopAsync (PipeConnection abandons the loop after its
        // ShutdownTimeout) can still deliver data afterwards. That data must not throw, must not
        // be counted in the queue depth, and its pooled buffer must be returned via disposal.
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        await transport.DisconnectAsync(TestContext.Current.CancellationToken);
        Assert.Equal(0, transport.IncomingQueueDepth);

        TrackingMemoryOwner owner = new(Encoding.UTF8.GetBytes("""{"type":"event","method":"module.event","params":{}}"""));
        await connection.RaiseDataReceivedEventAsync(owner, owner.Length);

        Assert.True(owner.IsDisposed);
        Assert.Equal(0, transport.IncomingQueueDepth);
    }

    [Fact]
    public async Task TestTransportDisconnectTimesOutWithHangingEventHandler()
    {
        TaskCompletionSource handlerStartedTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

        TestTimeProvider timeProvider = new();
        TestWebSocketConnection connection = new();
        TestTransport transport = new(connection, timeProvider)
        {
            ShutdownTimeout = TimeSpan.FromSeconds(10),
        };
        transport.RegisterEventMessage<TestEventArgs>("protocol.event");
        transport.OnEventReceived.AddObserver(e =>
        {
            handlerStartedTaskCompletionSource.TrySetResult();
            return new TaskCompletionSource<bool>().Task;
        });
        LogRecorder logs = new(transport.OnLogMessage);

        string json = """
                      {
                        "type": "event",
                        "method": "protocol.event",
                        "params": {
                          "paramName": "paramValue"
                        }
                      }
                      """;
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        await connection.RaiseDataReceivedEventAsync(json);
        await handlerStartedTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        // The shutdown timeout is elapsed on the virtual clock as soon as the disconnect arms it.
        Task disconnectTask = transport.DisconnectAsync(TestContext.Current.CancellationToken);
        await timeProvider.AdvanceUntilCompletedAsync(disconnectTask, transport.ShutdownTimeout + TimeSpan.FromMilliseconds(1), TestContext.Current.CancellationToken);
        await disconnectTask;

        await logs.WaitForAsync(log => log.Message.Contains("Timed out waiting for message processing to complete when the session ended")
                   && log.Level == WebDriverBiDiLogLevel.Warn, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TestTransportDisconnectTimesOutWithHangingEventHandlerAndQueuedMessages()
    {
        // Regression test for the shutdown liveness defect where DisconnectAsync
        // waited unbounded on the incoming message queue draining. A handler that
        // never completes suspends the reader task while it is processing the first
        // message, so a second message written to the queue is never read. The
        // wait must time out (within ShutdownTimeout) rather than hanging forever, and the
        // message behind the handler is then discarded.
        TaskCompletionSource handlerStartedTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

        TestTimeProvider timeProvider = new();
        TestWebSocketConnection connection = new();
        TestTransport transport = new(connection, timeProvider)
        {
            ShutdownTimeout = TimeSpan.FromSeconds(10),
        };
        transport.RegisterEventMessage<TestEventArgs>("protocol.event");
        transport.OnEventReceived.AddObserver(e =>
        {
            handlerStartedTaskCompletionSource.TrySetResult();
            return new TaskCompletionSource<bool>().Task;
        });
        LogRecorder logs = new(transport.OnLogMessage);

        string json = """
                      {
                        "type": "event",
                        "method": "protocol.event",
                        "params": {
                          "paramName": "paramValue"
                        }
                      }
                      """;
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        await connection.RaiseDataReceivedEventAsync(json);
        await handlerStartedTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        // With the reader task suspended in the hanging handler, this second
        // message is guaranteed to remain unread in the incoming message queue,
        // so the queue can never drain during shutdown.
        await connection.RaiseDataReceivedEventAsync(json);

        // The shutdown timeout is elapsed on the virtual clock as soon as the disconnect arms it.
        Task disconnectTask = transport.DisconnectAsync(TestContext.Current.CancellationToken);
        await timeProvider.AdvanceUntilCompletedAsync(disconnectTask, transport.ShutdownTimeout + TimeSpan.FromMilliseconds(1), TestContext.Current.CancellationToken);
        await disconnectTask;

        await logs.WaitForAsync(log => log.Message.Contains("Timed out waiting for message processing to complete when the session ended")
                   && log.Level == WebDriverBiDiLogLevel.Warn, TestContext.Current.CancellationToken);
        await logs.WaitForAsync(log => log.Message.Contains("Discarded 1 message(s) received but not processed when the session ended")
                   && log.Level == WebDriverBiDiLogLevel.Warn, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TestTransportDisconnectCompletesWithinShutdownTimeout()
    {

        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection)
        {
            ShutdownTimeout = TimeSpan.FromSeconds(5),
        };
        LogRecorder logs = new(transport.OnLogMessage);

        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        await transport.DisconnectAsync(TestContext.Current.CancellationToken);

        Assert.DoesNotContain(logs,
            log => log.Message.Contains("Timed out waiting for message processing to complete"));
    }

    [Fact]
    public async Task TestCanDisposeWithoutConnecting()
    {
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await transport.DisposeAsync();
    }

    [Fact]
    public async Task TestCanDisposeAfterConnectAndDisconnect()
    {
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        await transport.DisconnectAsync(TestContext.Current.CancellationToken);
        await transport.DisposeAsync();
    }

    [Fact]
    public async Task TestCanDisposeWhileConnected()
    {
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        await transport.DisposeAsync();
    }

    [Fact]
    public async Task TestDoubleDisposeDoesNotThrow()
    {
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        await transport.DisposeAsync();
        await transport.DisposeAsync();
    }

    [Fact]
    public async Task TestCanDisposeDefaultTransport()
    {
        Transport transport = new();
        await transport.DisposeAsync();
    }

    [Fact]
    public async Task TestDisconnectCancelsPendingCommandsAndDisposalRefusesMore()
    {
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        Command command = await transport.SendCommandAsync(new TestCommandParameters("module.command"), TestContext.Current.CancellationToken);
        Assert.Equal(1, transport.PendingCommandCount);

        // Disconnecting clears the pending collection, canceling the command it still held.
        await transport.DisconnectAsync(TestContext.Current.CancellationToken);
        Assert.True(command.IsCanceled);
        Assert.Equal(0, transport.PendingCommandCount);

        // Once disposed, the transport accepts no further commands.
        await transport.DisposeAsync();
        await Assert.ThrowsAsync<ObjectDisposedException>(async () => await transport.SendCommandAsync(new TestCommandParameters("module.command"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task TestDisposeSuppressesExceptionFromReleasingResources()
    {
        TestWebSocketConnection connection = new();
        TestTransport transport = new(connection);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        transport.ReleaseFailure = new WebDriverBiDiException("Simulated release failure");
        await transport.DisposeAsync();
    }

    [Fact]
    public async Task TestDisposeLogsExceptionFromReleasingResources()
    {
        TestWebSocketConnection connection = new();
        TestTransport transport = new(connection);
        LogRecorder logs = new(transport.OnLogMessage);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        transport.ReleaseFailure = new WebDriverBiDiException("Simulated release failure");
        await transport.DisposeAsync();
        await logs.WaitForAsync(log => log.Message.Contains("Unexpected exception while the session was ending")
                   && log.Message.Contains("Simulated release failure")
                   && log.Level == WebDriverBiDiLogLevel.Warn
                   && log.ComponentName == Transport.LoggerComponentName, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TestSendingCommandAfterDisposeThrows()
    {
        TestWebSocketConnection connection = new();
        TestTransport transport = new(connection);
        await transport.DisposeAsync();
        await Assert.ThrowsAsync<ObjectDisposedException>(async () => await transport.SendCommandAsync(new TestCommandParameters("module.command"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task TestReplyBeingProcessedWhenDisconnectingCompletesItsCommand()
    {
        TaskCompletionSource processing = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection)
        {
            ShutdownTimeout = Timeout.InfiniteTimeSpan,
            MessageProcessingStarted = () => processing.TrySetResult(),
            MessageProcessingGate = () => gate.Task,
        };
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        Command answered = await transport.SendCommandAsync(new TestCommandParameters("module.command"), TestContext.Current.CancellationToken);
        Command unanswered = await transport.SendCommandAsync(new TestCommandParameters("module.command"), TestContext.Current.CancellationToken);

        await connection.RaiseDataReceivedEventAsync($$"""{ "type": "success", "id": {{answered.CommandId}}, "result": { "value": "reply" } }""");
        await processing.Task.WaitAsync(DeadlockDetectionTimeout, TestContext.Current.CancellationToken);
        Task disconnectTask = transport.DisconnectAsync(TestContext.Current.CancellationToken);

        // The unanswered command ends when the disconnect clears the pending commands, while the reader is still held.
        Assert.True(await unanswered.WaitForCompletionAsync(DeadlockDetectionTimeout, TestContext.Current.CancellationToken));
        Assert.True(unanswered.IsCanceled);
        gate.TrySetResult();
        await disconnectTask.WaitAsync(DeadlockDetectionTimeout, TestContext.Current.CancellationToken);

        Assert.False(answered.IsCanceled);
        Assert.True(answered.TryGetResult(out CommandResult? result));
        Assert.Equal("reply", Assert.IsType<TestCommandResult>(result).Value);
        Assert.Equal(0, transport.PendingCommandCount);
    }

    [Fact]
    public async Task TestReplyWhoseProcessingOutlastsShutdownTimeoutCancelsItsCommand()
    {
        TaskCompletionSource processing = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestTimeProvider timeProvider = new();
        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection, timeProvider)
        {
            MessageProcessingStarted = () => processing.TrySetResult(),
            MessageProcessingGate = () => gate.Task,
        };
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        Command command = await transport.SendCommandAsync(new TestCommandParameters("module.command"), TestContext.Current.CancellationToken);

        await connection.RaiseDataReceivedEventAsync($$"""{ "type": "success", "id": {{command.CommandId}}, "result": { "value": "reply" } }""");
        await processing.Task.WaitAsync(DeadlockDetectionTimeout, TestContext.Current.CancellationToken);
        Task disconnectTask = transport.DisconnectAsync(TestContext.Current.CancellationToken);
        await timeProvider.AdvanceUntilCompletedAsync(disconnectTask, transport.ShutdownTimeout + TimeSpan.FromMilliseconds(1), TestContext.Current.CancellationToken);
        await disconnectTask;

        Assert.True(command.IsCanceled);
        Assert.Equal(0, transport.PendingCommandCount);
        gate.TrySetResult();
    }

    [Fact]
    public async Task TestDisconnectCompletesTeardownWhenConnectionStopThrows()
    {
        TestWebSocketConnection connection = new();
        TestTransport transport = new(connection);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        Command command = await transport.SendCommandAsync(new TestCommandParameters("module.command"), TestContext.Current.CancellationToken);
        Assert.False(command.IsCanceled);

        // Stopping the connection fails partway through the teardown sequence.
        connection.ThrowOnStop = true;
        connection.BypassStop = false;
        LogRecorder messages = new(transport.OnLogMessage);
        await transport.DisconnectAsync(TestContext.Current.CancellationToken);
        await messages.WaitForAsync(log => log.Message.Contains("Simulated stop failure") && log.Level == WebDriverBiDiLogLevel.Warn, TestContext.Current.CancellationToken);

        // The rest of the teardown must still have run: the pending command is canceled rather than left to wait
        // out its timeout.
        Assert.True(command.IsCanceled);

        // The queue is closed too, so its reader has ended. Had it not, this disconnect would wait for the reader
        // and log that it gave up.
        await transport.DisconnectAsync(TestContext.Current.CancellationToken);
        Assert.DoesNotContain(messages.Messages, message => message.StartsWith("Timed out", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TestDisconnectInterruptsSendInProgressAndRefusesWaitingSend(bool throwOnFirstStop)
    {
        CancellationToken testCancellationToken = TestContext.Current.CancellationToken;
        int writeCount = 0;
        TestTimeProvider timeProvider = new();
        FirstStopConnection connection = new(timeProvider) { ThrowOnFirstStop = throwOnFirstStop };
        connection.WriteHandler = async cancellationToken =>
        {
            Interlocked.Increment(ref writeCount);
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        };
        await using TestTransport transport = new(connection, timeProvider);
        LogRecorder warnings = new(transport.OnLogMessage, e => e.Level == WebDriverBiDiLogLevel.Warn);
        await transport.ConnectAsync("ws://localhost", testCancellationToken);

        // Both sends run synchronously as far as they can: one into the write, the other into the wait behind it.
        Task<Command> blockedSend = transport.SendCommandAsync(new TestCommandParameters("module.blocked"), testCancellationToken);
        Task<Command> waitingSend = transport.SendCommandAsync(new TestCommandParameters("module.waiting"), testCancellationToken);
        Assert.Equal(1, writeCount);

        // The send may finish for one shutdown timeout, and is then interrupted.
        Task disconnectTask = transport.DisconnectAsync(testCancellationToken);
        if (throwOnFirstStop)
        {
            // The stop runs on the thread pool, so the clock could otherwise run out before it has failed.
            await warnings.WaitForAsync(entry => entry.Message.Contains("Simulated stop failure"), testCancellationToken);
        }

        await timeProvider.AdvanceUntilCompletedAsync(disconnectTask, connection.ShutdownTimeout, testCancellationToken);
        await disconnectTask;

        Assert.Equal(TransportState.Disconnected, transport.State);
        await Assert.ThrowsAsync<WebDriverBiDiConnectionException>(async () => await blockedSend);
        await Assert.ThrowsAsync<WebDriverBiDiConnectionException>(async () => await waitingSend);
        Assert.Equal(1, writeCount);
        await warnings.FlushAsync(connection.RaiseLogMessageEventAsync, testCancellationToken);
        Assert.Equal(throwOnFirstStop ? 1 : 0, warnings.Messages.Count(message => message.Contains("Simulated stop failure")));
    }

    [Fact]
    public async Task TestDisposeInterruptsSendInProgress()
    {
        CancellationToken testCancellationToken = TestContext.Current.CancellationToken;
        TestTimeProvider timeProvider = new();
        TestReceiveLoopWebSocketConnection connection = new(timeProvider)
        {
            WriteHandler = cancellationToken => Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken),
        };

        TestTransport transport = new(connection, timeProvider);
        LogRecorder warnings = new(transport.OnLogMessage, e => e.Level == WebDriverBiDiLogLevel.Warn);
        await transport.ConnectAsync("ws://localhost", testCancellationToken);
        Task<Command> blockedSend = transport.SendCommandAsync(new TestCommandParameters("module.command"), testCancellationToken);

        // The send may finish for one shutdown timeout, and is then interrupted.
        Task disposeTask = transport.DisposeAsync().AsTask();
        await timeProvider.AdvanceUntilCompletedAsync(disposeTask, connection.ShutdownTimeout, testCancellationToken);
        await disposeTask;

        Assert.Equal(TransportState.Disconnected, transport.State);
        await Assert.ThrowsAsync<WebDriverBiDiConnectionException>(async () => await blockedSend);

        // The transport does not take its own stop of the connection for someone else's.
        await warnings.FlushAsync(connection.RaiseLogMessageEventAsync, testCancellationToken);
        Assert.DoesNotContain(warnings.Messages, message => message.Contains("something other than its transport"));
    }

    [Fact]
    public async Task TestDisposeTearsDownSessionWhenSendCannotBeInterrupted()
    {
        CancellationToken testCancellationToken = TestContext.Current.CancellationToken;
        TaskCompletionSource releaseWrite = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestTimeProvider timeProvider = new();
        TestReceiveLoopWebSocketConnection connection = new(timeProvider);
        TestTransport transport = new(connection, timeProvider);
        await transport.ConnectAsync("ws://localhost", testCancellationToken);
        Command unansweredCommand = await transport.SendCommandAsync(new TestCommandParameters("module.unanswered"), testCancellationToken);

        // The write ignores its token, as a custom connection's can, so stopping the connection does not end it.
        connection.WriteHandler = _ => releaseWrite.Task;
        Task<Command> blockedSend = transport.SendCommandAsync(new TestCommandParameters("module.blocked"), testCancellationToken);
        try
        {
            Task disposeTask = transport.DisposeAsync().AsTask();
            await timeProvider.AdvanceUntilCompletedAsync(disposeTask, transport.ShutdownTimeout + TimeSpan.FromMilliseconds(1), testCancellationToken);
            await disposeTask;

            Assert.Equal(TransportState.Disconnected, transport.State);
            Assert.False(connection.IsActive);
            Assert.True(unansweredCommand.IsCanceled);

            // The write is still running, and no longer holds up its caller.
            await timeProvider.AdvanceUntilCompletedAsync(blockedSend, connection.ShutdownTimeout + TimeSpan.FromMilliseconds(1), testCancellationToken);
            await Assert.ThrowsAsync<WebDriverBiDiConnectionException>(() => blockedSend);
        }
        finally
        {
            releaseWrite.TrySetResult();
        }
    }

    [Fact]
    public async Task TestDisposeEndsPendingCommandsWhenDisconnectNeverFinishes()
    {
        CancellationToken testCancellationToken = TestContext.Current.CancellationToken;
        TaskCompletionSource releaseStop = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestTimeProvider timeProvider = new();
        FirstStopConnection connection = new(timeProvider) { FirstStopBarrier = releaseStop.Task };
        TestTransport transport = new(connection, timeProvider);
        await transport.ConnectAsync("ws://localhost", testCancellationToken);
        Command command = await transport.SendCommandAsync(new TestCommandParameters("module.command"), testCancellationToken);
        Task disconnectTask = transport.DisconnectAsync(testCancellationToken);
        try
        {
            Assert.Equal(TransportState.Disconnecting, transport.State);

            Task disposeTask = transport.DisposeAsync().AsTask();
            await timeProvider.AdvanceUntilCompletedAsync(disposeTask, connection.ShutdownTimeout + TimeSpan.FromMilliseconds(1), testCancellationToken);
            await disposeTask;
            Assert.True(command.IsCanceled);
        }
        finally
        {
            releaseStop.TrySetResult();
        }

        // The disconnect was waiting for the same ending.
        await disconnectTask.WaitAsync(DeadlockDetectionTimeout, testCancellationToken);
    }

    [Fact]
    public async Task TestDisconnectWithCanceledTokenLeavesSendInProgress()
    {
        CancellationToken testCancellationToken = TestContext.Current.CancellationToken;
        TaskCompletionSource releaseWrite = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestReceiveLoopWebSocketConnection connection = new() { WriteHandler = _ => releaseWrite.Task };
        await using TestTransport transport = new(connection);
        await transport.ConnectAsync("ws://localhost", testCancellationToken);
        Task<Command> sendTask = transport.SendCommandAsync(new TestCommandParameters("module.command"), testCancellationToken);
        try
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await transport.DisconnectAsync(new CancellationToken(true)));
            Assert.Equal(0, connection.StopCallCount);
        }
        finally
        {
            releaseWrite.TrySetResult();
        }

        await sendTask;
        Assert.Equal(TransportState.Connected, transport.State);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task TestCancelingDisconnectEndsWaitForMessageProcessing(int heldEventCount)
    {
        const string EventJson = """{"type":"event","method":"protocol.event","params":{"paramName":"paramValue"}}""";
        CancellationToken testCancellationToken = TestContext.Current.CancellationToken;
        TaskCompletionSource handlerBlocked = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource releaseHandler = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using CancellationTokenSource cancellationTokenSource = new();
        int eventCount = 0;
        TestWebSocketConnection connection = new()
        {
            // The disconnect has begun to end the session.
            StopStarted = () =>
            {
                cancellationTokenSource.Cancel();
                return Task.CompletedTask;
            },
        };

        // The virtual clock never advances, so only the cancellation can end the waits.
        await using TestTransport transport = new(connection, new TestTimeProvider()) { EventHandlerExceptionBehavior = TransportErrorBehavior.Collect };
        transport.RegisterEventMessage<TestEventArgs>("protocol.event");
        transport.OnEventReceived.AddObserver(e =>
        {
            if (Interlocked.Increment(ref eventCount) == 1)
            {
                throw new InvalidOperationException("Collected failure");
            }

            handlerBlocked.TrySetResult();
            return releaseHandler.Task;
        });
        LogRecorder logs = new(transport.OnLogMessage);

        await transport.ConnectAsync("ws://localhost", testCancellationToken);
        await connection.RaiseDataReceivedEventAsync(EventJson);
        await connection.RaiseDataReceivedEventAsync(EventJson);
        await handlerBlocked.Task.WaitAsync(TestTimeouts.SafetyBound, testCancellationToken);
        for (int i = 1; i < heldEventCount; i++)
        {
            // An event behind the one being handled keeps the queue from emptying.
            await connection.RaiseDataReceivedEventAsync(EventJson);
        }

        try
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => transport.DisconnectAsync(cancellationTokenSource.Token).WaitAsync(TestTimeouts.SafetyBound, testCancellationToken));
            Assert.Equal(TransportState.Disconnecting, transport.State);

            // The canceled disconnect did not claim the collected error. A further one waits for the handler too.
            Task secondDisconnect = transport.DisconnectAsync(testCancellationToken);
            Assert.False(secondDisconnect.IsCompleted);
            releaseHandler.TrySetResult();
            AggregateException exception = await Assert.ThrowsAsync<AggregateException>(() => secondDisconnect.WaitAsync(TestTimeouts.SafetyBound, testCancellationToken));
            Assert.Contains("Collected failure", exception.ToString());
            Assert.DoesNotContain(logs, log => log.Message.StartsWith("Timed out", StringComparison.Ordinal));
        }
        finally
        {
            releaseHandler.TrySetResult();
        }
    }

    [Fact]
    public async Task TestCommandSentFromHandlerDuringDisconnectFailsFastWithoutWaitingForShutdownTimeout()
    {
        // DisconnectAsync marks the transport disconnected, then holds the connection lock while
        // it waits (up to ShutdownTimeout) for the message-processing task. A synchronous event
        // handler that sends a command inside that window must fail immediately with a connection
        // exception; if it instead blocked on the lock, the handler (and so the processing task,
        // and so the disconnect) could not finish until the shutdown wait timed out.
        //
        // The transport's clock is virtual and never advanced, so neither the shutdown wait nor the
        // connection lock wait can ever time out. The disconnect can therefore complete only because
        // the handler's send failed at once; a send that blocked on the lock would leave it waiting,
        // and the deadlock detector below would fail the test. Nothing depends on how long it takes.
        TaskCompletionSource handlerStartedTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource disconnectReachedConnectionTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Exception? handlerException = null;

        StopSignalingWebSocketConnection connection = new(disconnectReachedConnectionTaskCompletionSource);
        TestTimeProvider timeProvider = new();
        await using TestTransport transport = new(connection, timeProvider);
        transport.RegisterEventMessage<TestEventArgs>("protocol.event");
        transport.OnEventReceived.AddObserver(async e =>
        {
            handlerStartedTaskCompletionSource.TrySetResult();

            // Connection.StopAsync is called by DisconnectAsync only after it has marked the
            // transport disconnected and while it still holds the connection lock.
            await disconnectReachedConnectionTaskCompletionSource.Task;
            try
            {
                await transport.SendCommandAsync(new TestCommandParameters("module.command"));
            }
            catch (Exception ex)
            {
                handlerException = ex;
            }
        });

        string json = """
                      {
                        "type": "event",
                        "method": "protocol.event",
                        "params": {
                          "paramName": "paramValue"
                        }
                      }
                      """;
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        await connection.RaiseDataReceivedEventAsync(json);
        await handlerStartedTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        try
        {
            // The handler's send fails at once, so the processing task finishes as soon as the handler
            // returns, and the disconnect with it.
            await transport.DisconnectAsync(TestContext.Current.CancellationToken).WaitAsync(DeadlockDetectionTimeout, TestContext.Current.CancellationToken);
        }
        finally
        {
            // Should the send ever block again, the deadlock detector fails the test, but disposing the
            // transport would then wait on the same never-advanced shutdown timeout and hang the run.
            // Elapsing every timeout lets a deadlocked disconnect unwind so the failure is reported; after
            // a disconnect that completed, there is nothing left for the advance to affect.
            timeProvider.Advance(TimeSpan.FromHours(1));
        }

        WebDriverBiDiConnectionException connectionException = Assert.IsType<WebDriverBiDiConnectionException>(handlerException);
        Assert.Contains("Transport must be connected", connectionException.Message);
    }

    [Fact]
    [Trait("Rule", "C-29")]
    public async Task TestAMessageDuringTheCloseAfterACanceledDisconnectIsReleased()
    {
        Gate stop = new();
        ScriptedConnection connection = new() { OnStop = _ => stop.PassAsync() };
        Transport transport = new(connection);
        await transport.ConnectAsync(Url, TestToken);
        using CancellationTokenSource callerTokenSource = new();
        Task disconnectTask = transport.DisconnectAsync(callerTokenSource.Token);
        await stop.Reached;
        callerTokenSource.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => WithinBoundAsync(disconnectTask));

        TrackingMemoryOwner late = new(Message);
        await connection.DeliverAsync(late, late.Length);

        // It is still accepted, so it is released once it has been processed.
        stop.Open();
        await WithinBoundAsync(transport.DisposeAsync().AsTask());
        Assert.True(late.IsDisposed);
    }

    [Fact]
    public async Task TestStopEndsACommandThatAHandlerWaitsForWhileMessagesAreQueued()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TaskCompletionSource commandSent = new(TaskCreationOptions.RunContinuationsAsynchronously);
        List<bool> commandOutcomes = [];
        TestWebSocketConnection connection = new();
        TestTransport transport = new(connection, new TestTimeProvider());
        transport.RegisterEventMessage<TestEventArgs>("protocol.event");
        transport.OnEventReceived.AddObserver(async _ =>
        {
            if (commandSent.Task.IsCompleted)
            {
                return;
            }

            Command command = await transport.SendCommandAsync(new TestCommandParameters("module.command"), cancellationToken);
            commandSent.TrySetResult();
            await command.WaitForCompletionAsync(Timeout.InfiniteTimeSpan, cancellationToken);
            commandOutcomes.Add(command.IsCanceled);
        });
        await transport.ConnectAsync(Url, cancellationToken);
        await connection.RaiseDataReceivedEventAsync(EventJson);
        await commandSent.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
        await connection.RaiseDataReceivedEventAsync(EventJson);

        // Nothing advances the clock, so a stop that waited out a timeout would not finish.
        await transport.DisconnectAsync(cancellationToken).WaitAsync(TestTimeouts.SafetyBound, cancellationToken);

        Assert.True(Assert.Single(commandOutcomes));
        await transport.DisposeAsync();
    }

    [Fact]
    public async Task TestStopLeavesACommandWhoseReplyIsQueuedToBeCompleted()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TaskCompletionSource handlerEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource releaseHandler = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        TestTransport transport = new(connection, new TestTimeProvider());
        transport.RegisterEventMessage<TestEventArgs>("protocol.event");
        transport.OnEventReceived.AddObserver(async _ =>
        {
            handlerEntered.TrySetResult();
            await releaseHandler.Task;
        });
        await transport.ConnectAsync(Url, cancellationToken);
        Command answeredCommand = await transport.SendCommandAsync(new TestCommandParameters("module.command"), cancellationToken);
        Command unansweredCommand = await transport.SendCommandAsync(new TestCommandParameters("module.command"), cancellationToken);
        await connection.RaiseDataReceivedEventAsync(EventJson);
        await handlerEntered.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
        await connection.RaiseDataReceivedEventAsync($$"""{ "type": "success", "id": {{answeredCommand.CommandId}}, "result": { "value": "command result value" } }""");

        Task disconnectTask = transport.DisconnectAsync(cancellationToken);
        Assert.True(await unansweredCommand.WaitForCompletionAsync(Timeout.InfiniteTimeSpan, cancellationToken).WaitAsync(TestTimeouts.SafetyBound, cancellationToken));
        Assert.True(unansweredCommand.IsCanceled);
        Assert.False(answeredCommand.IsCanceled);
        releaseHandler.TrySetResult();
        await disconnectTask.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);

        Assert.True(answeredCommand.TryGetResult(out CommandResult? result));
        Assert.Equal("command result value", Assert.IsType<TestCommandResult>(result).Value);
        await transport.DisposeAsync();
    }

    [Fact]
    [Trait("Rule", "T-17")]
    public async Task TestDisposalDuringAStopLeavesReceivedMessagesToBeProcessed()
    {
        const int MessageCount = 5;
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TaskCompletionSource handlerEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource releaseHandler = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int handledCount = 0;
        TestTimeProvider timeProvider = new();
        StallingStopConnection connection = new(timeProvider);
        TestTransport transport = new(connection, timeProvider);
        transport.RegisterEventMessage<TestEventArgs>("protocol.event");
        transport.OnEventReceived.AddObserver(async _ =>
        {
            handlerEntered.TrySetResult();
            await releaseHandler.Task;
            handledCount++;
        });
        await transport.ConnectAsync(Url, cancellationToken);
        for (int i = 0; i < MessageCount; i++)
        {
            await connection.RaiseDataReceivedEventAsync(EventJson);
        }

        await handlerEntered.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
        Task stopTask = transport.DisconnectAsync(cancellationToken);
        await connection.StopEntered.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
        Task disposeTask = transport.DisposeAsync().AsTask();
        connection.ReleaseStop.TrySetResult();
        releaseHandler.TrySetResult();
        await disposeTask.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
        await stopTask.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);

        Assert.Equal(MessageCount, handledCount);
        Assert.Equal(0, transport.IncomingQueueDepth);
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 1)]
    public async Task TestStopParsesQueuedMessagesOnlyForAPendingCommandAndUntilShutdownTimeout(bool hasPendingCommand, int expectedParseCount)
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TaskCompletionSource handlerEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource releaseHandler = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestTimeProvider timeProvider = new();
        TestWebSocketConnection connection = new();
        await using ParseObservingTransport transport = new(connection, timeProvider);
        transport.RegisterEventMessage<TestEventArgs>("protocol.event");
        transport.OnEventReceived.AddObserver(async _ =>
        {
            handlerEntered.TrySetResult();
            await releaseHandler.Task;
        });
        await transport.ConnectAsync(Url, cancellationToken);
        Command? command = hasPendingCommand ? await transport.SendCommandAsync(new TestCommandParameters("module.command"), cancellationToken) : null;
        for (int i = 0; i < 4; i++)
        {
            await connection.RaiseDataReceivedEventAsync(EventJson);
        }

        await handlerEntered.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
        int parseCount = 0;
        transport.ParseObserver = () =>
        {
            if (command?.IsCanceled == true)
            {
                // The search is over, and the messages are being discarded.
                return;
            }

            // Parsing the first of the three queued messages takes all the time there is.
            parseCount++;
            timeProvider.Advance(transport.ShutdownTimeout);
        };
        Task stopTask = transport.DisconnectAsync(cancellationToken);
        if (!hasPendingCommand)
        {
            // Otherwise only the parsing takes time, so that the stop cannot run out of it before then.
            await timeProvider.AdvanceUntilCompletedAsync(stopTask, transport.ShutdownTimeout, cancellationToken);
        }

        await stopTask.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
        int parseCountDuringStop = parseCount;
        transport.ParseObserver = null;
        releaseHandler.TrySetResult();

        Assert.Equal(expectedParseCount, parseCountDuringStop);
        Assert.Equal(hasPendingCommand, command?.IsCanceled ?? false);
    }

    [Fact]
    [Trait("Rule", "T-21")]
    public async Task TestCanceledStopLeavesAnAnsweredCommandToItsReply()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TaskCompletionSource handlerEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource releaseHandler = new(TaskCreationOptions.RunContinuationsAsynchronously);
        StallingStopConnection connection = new();
        await using TestTransport transport = new(connection, new TestTimeProvider());
        transport.RegisterEventMessage<TestEventArgs>("protocol.event");
        transport.OnEventReceived.AddObserver(async _ =>
        {
            handlerEntered.TrySetResult();
            await releaseHandler.Task;
        });
        await transport.ConnectAsync(Url, cancellationToken);
        try
        {
            Command answered = await transport.SendCommandAsync(new TestCommandParameters("module.command"), cancellationToken);
            Command unanswered = await transport.SendCommandAsync(new TestCommandParameters("module.command"), cancellationToken);
            await connection.RaiseDataReceivedEventAsync(EventJson);
            await handlerEntered.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
            await connection.RaiseDataReceivedEventAsync($$"""{ "type": "success", "id": {{answered.CommandId}}, "result": { "value": "answer" } }""");

            // The command with no reply ends before the connection is stopped.
            using CancellationTokenSource stopCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            Task stopTask = transport.DisconnectAsync(stopCancellation.Token);
            await connection.StopEntered.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
            Assert.True(unanswered.IsCanceled);
            stopCancellation.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await stopTask.WaitAsync(TestTimeouts.SafetyBound, cancellationToken));

            connection.ReleaseStop.TrySetResult();
            releaseHandler.TrySetResult();
            Assert.True(await answered.WaitForCompletionAsync(TestTimeouts.SafetyBound, cancellationToken));
            Assert.False(answered.IsCanceled);
            Assert.True(answered.TryGetResult(out _));
        }
        finally
        {
            connection.ReleaseStop.TrySetResult();
            releaseHandler.TrySetResult();
        }
    }

    [Fact]
    public async Task TestStopWithoutShutdownTimeoutCancelsPendingCommands()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        await using TestTransport transport = new(new TestWebSocketConnection(), new TestTimeProvider())
        {
            ShutdownTimeout = TimeSpan.Zero,
        };
        await transport.ConnectAsync(Url, cancellationToken);
        Command command = await transport.SendCommandAsync(new TestCommandParameters("module.command"), cancellationToken);

        await transport.DisconnectAsync(cancellationToken);

        Assert.True(command.IsCanceled);
    }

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
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Rule", "E-50")]
    [Trait("Rule", "T-31")]
    public async Task TestCancelingAStopThatWaitsForDeliveryStillThrowsTheErrorsItTook(bool isErrorCollected)
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        using CancellationTokenSource stopCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        TestTimeProvider timeProvider = new();
        await using TestTransport transport = new(new TestWebSocketConnection(), timeProvider) { EventHandlerExceptionBehavior = TransportErrorBehavior.Collect };
        await transport.ConnectAsync(Url, cancellationToken);
        InvalidOperationException collectedError = new("collected");
        if (isErrorCollected)
        {
            transport.CaptureEventHandlerError(collectedError);
        }

        // Read once the stop has been given the errors, to find how long it can still wait for delivery.
        timeProvider.TimestampReading = () =>
        {
            if (transport.State == TransportState.Disconnected)
            {
                stopCancellation.Cancel();
            }
        };
        Exception? exception = await Record.ExceptionAsync(() => transport.DisconnectAsync(stopCancellation.Token).WaitAsync(TestTimeouts.SafetyBound, cancellationToken));

        if (isErrorCollected)
        {
            Assert.Same(collectedError, Assert.Single(Assert.IsType<AggregateException>(exception).InnerExceptions));
        }
        else
        {
            Assert.Equal(stopCancellation.Token, Assert.IsAssignableFrom<OperationCanceledException>(exception).CancellationToken);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Rule", "E-34")]
    [Trait("Rule", "T-46")]
    [Trait("Rule", "T-48")]
    public async Task TestHandlersOfAnEndEventFollowItsCollectorsWithoutHoldingUpTheEnding(bool hasShutdownTimeout)
    {
        Gate filter = new();
        TestTimeProvider timeProvider = new();
        ScriptedTransport transport = new(new ScriptedConnection(), timeProvider);
        if (!hasShutdownTimeout)
        {
            transport.ShutdownTimeout = TimeSpan.Zero;
        }

        LogRecorder warnings = new(transport.OnLogMessage, entry => entry.Level == WebDriverBiDiLogLevel.Warn);
        EventDataCollector<TransportDisconnectedEventArgs> collector = transport.OnDisconnected.AddDataCollector(_ =>
        {
            filter.PassAsync(true).GetAwaiter().GetResult();
            return true;
        });
        TaskCompletionSource<int> collectedWhenCalled = new(TaskCreationOptions.RunContinuationsAsynchronously);
        transport.OnDisconnected.AddObserver(_ => collectedWhenCalled.SetResult(collector.TakeCollectedEventData().Count));
        await transport.ConnectAsync(Url, TestToken);

        Task disposeTask = transport.DisposeAsync().AsTask();
        if (hasShutdownTimeout)
        {
            await filter.Reached;
            await timeProvider.AdvanceUntilCompletedAsync(disposeTask, transport.ShutdownTimeout, TestToken);
        }

        await WithinBoundAsync(disposeTask);
        await filter.Reached;
        Assert.False(collectedWhenCalled.Task.IsCompleted);
        filter.Open();
        Assert.Equal(1, await WithinBoundAsync(collectedWhenCalled.Task));
        if (hasShutdownTimeout)
        {
            await warnings.WaitForAsync(entry => entry.Message.StartsWith("Timed out waiting for the filter of a data collector of OnDisconnected or OnConnectionLost", StringComparison.Ordinal), TestToken);
        }
    }

    /// <summary>
    /// A connection whose first stop can be made to fail, or to wait.
    /// </summary>
    private sealed class FirstStopConnection(TimeProvider? timeProvider = null) : TestReceiveLoopWebSocketConnection(timeProvider)
    {
        public bool ThrowOnFirstStop { get; set; }

        public Task? FirstStopBarrier { get; set; }

        protected override async Task StopConnectionAsync(CancellationToken cancellationToken)
        {
            await base.StopConnectionAsync(cancellationToken);
            if (this.FirstStopBarrier is not null && this.StopCallCount == 1)
            {
                await this.FirstStopBarrier;
            }

            if (this.ThrowOnFirstStop && this.StopCallCount == 1)
            {
                throw new InvalidOperationException("Simulated stop failure");
            }
        }
    }

    private sealed class StopSignalingWebSocketConnection : TestWebSocketConnection
    {
        private readonly TaskCompletionSource stopCalledTaskCompletionSource;

        public StopSignalingWebSocketConnection(TaskCompletionSource stopCalledTaskCompletionSource)
        {
            this.stopCalledTaskCompletionSource = stopCalledTaskCompletionSource;
        }

        protected override Task StopConnectionAsync(CancellationToken cancellationToken)
        {
            this.stopCalledTaskCompletionSource.TrySetResult();
            return base.StopConnectionAsync(cancellationToken);
        }
    }

    private sealed class UnendableCommand(long commandId, CommandParameters parameters) : Command(commandId, parameters)
    {
        public override bool Cancel() => throw new InvalidOperationException("command end failure");

        public override bool SetException(Exception exception) => throw new InvalidOperationException("command end failure");
    }
}
