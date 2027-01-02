namespace WebDriverBiDi.Protocol;

using WebDriverBiDi.TestUtilities;
using Xunit.Sdk;

/// <summary>
/// Tests of unhandled errors: which are collected, which end the session, and who is given them.
/// </summary>
public partial class TransportTests
{
    [Fact]
    public async Task TestExceptionInTransportEventReceivedCanCollect()
    {
        TaskCompletionSource taskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection)
        {
            EventHandlerExceptionBehavior = TransportErrorBehavior.Collect,
        };
        transport.RegisterEventMessage<TestEventArgs>("protocol.event");
        transport.OnEventReceived.AddObserver(e =>
        {
            taskCompletionSource.TrySetResult();
            throw new WebDriverBiDiException("This is an unexpected exception");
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
        await taskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        AggregateException exception = await Assert.ThrowsAnyAsync<AggregateException>(async () => await transport.DisconnectAsync(TestContext.Current.CancellationToken));
        Assert.Contains("Normal shutdown", exception.Message);
        Assert.IsType<WebDriverBiDiException>(exception.InnerException);
        Assert.Contains("This is an unexpected exception", exception.InnerException.Message);
    }

    [Fact]
    public async Task TestExceptionInTransportEventReceivedCanCollectMultiple()
    {
        TaskCompletionSource firstEventTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource secondEventTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int callCount = 0;

        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection)
        {
            EventHandlerExceptionBehavior = TransportErrorBehavior.Collect,
        };
        transport.RegisterEventMessage<TestEventArgs>("protocol.event");
        transport.OnEventReceived.AddObserver(e =>
        {
            try
            {
                throw new WebDriverBiDiException("This is an unexpected exception");
            }
            finally
            {
                if (Interlocked.Increment(ref callCount) == 1)
                {
                    firstEventTaskCompletionSource.TrySetResult();
                }
                else
                {
                    secondEventTaskCompletionSource.TrySetResult();
                }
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
        await firstEventTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        await connection.RaiseDataReceivedEventAsync(json);
        await secondEventTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        AggregateException exception = await Assert.ThrowsAnyAsync<AggregateException>(async () => await transport.DisconnectAsync(TestContext.Current.CancellationToken));
        Assert.Contains("Normal shutdown", exception.Message);
        Assert.Equal(2, exception.InnerExceptions.Count);
        Assert.All(exception.InnerExceptions, e => Assert.IsType<WebDriverBiDiException>(e));
        Assert.All(exception.InnerExceptions, e => Assert.Contains("This is an unexpected exception", e.Message));
    }

    [Fact]
    public async Task TestAsyncFaultingObserverOfEventHandlerErrorOccurredDoesNotCauseFeedbackLoop()
    {
        // A failure in an observer of OnEventHandlerErrorOccurred is captured without
        // re-raising OnEventHandlerErrorOccurred; re-raising would re-invoke the same
        // failing observer again in an unbounded feedback loop of error events.
        int errorObserverInvocationCount = 0;
        int capturedErrorCount = 0;
        TaskCompletionSource secondCaptureTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection)
        {
            EventHandlerExceptionBehavior = TransportErrorBehavior.Collect,
            AfterUnhandledErrorCaptured = () =>
            {
                if (Interlocked.Increment(ref capturedErrorCount) == 2)
                {
                    secondCaptureTaskCompletionSource.TrySetResult();
                }
            },
        };
        transport.RegisterEventMessage<TestEventArgs>("protocol.event");
        transport.OnEventReceived.AddObserver(
            async e =>
            {
                await Task.Yield();
                throw new WebDriverBiDiException("original handler failure");
            },
            ObservableEventHandlerOptions.RunHandlerAsynchronously);
        transport.OnEventHandlerErrorOccurred.AddObserver(
            async e =>
            {
                Interlocked.Increment(ref errorObserverInvocationCount);
                await Task.Yield();
                throw new WebDriverBiDiException("error observer failure");
            },
            ObservableEventHandlerOptions.RunHandlerAsynchronously);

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

        // The original handler failure is captured after the error event is raised; the
        // error observer's own asynchronous fault is captured without re-raising.
        await secondCaptureTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Assert.Equal(1, Volatile.Read(ref errorObserverInvocationCount));
        Assert.Equal(2, Volatile.Read(ref capturedErrorCount));

        // A feedback loop would keep re-invoking the error observer and capturing further errors,
        // every one of which would surface as an extra inner exception on disconnect; the exact
        // count below is the deterministic negative check.

        AggregateException exception = await Assert.ThrowsAnyAsync<AggregateException>(async () => await transport.DisconnectAsync(TestContext.Current.CancellationToken));
        Assert.Equal(2, exception.InnerExceptions.Count);
        Assert.Contains(exception.InnerExceptions, e => e.Message.Contains("original handler failure"));
        Assert.Contains(exception.InnerExceptions, e => e.Message.Contains("error observer failure"));
    }

    [Fact]
    public async Task TestSyncFaultingObserverOfEventHandlerErrorOccurredDoesNotDerailErrorCapture()
    {
        // A synchronously throwing observer of OnEventHandlerErrorOccurred must not
        // prevent the original handler failure from being captured, must have its own
        // failure captured as an event-handler error (rather than escaping to the
        // message loop, where it would be classified as a protocol error), and must
        // not cause a feedback loop of error events.
        int errorObserverInvocationCount = 0;
        int capturedErrorCount = 0;
        TaskCompletionSource secondCaptureTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection)
        {
            EventHandlerExceptionBehavior = TransportErrorBehavior.Collect,
            AfterUnhandledErrorCaptured = () =>
            {
                if (Interlocked.Increment(ref capturedErrorCount) == 2)
                {
                    secondCaptureTaskCompletionSource.TrySetResult();
                }
            },
        };
        transport.RegisterEventMessage<TestEventArgs>("protocol.event");
        transport.OnEventReceived.AddObserver(e => throw new WebDriverBiDiException("original handler failure"));
        transport.OnEventHandlerErrorOccurred.AddObserver(e =>
        {
            Interlocked.Increment(ref errorObserverInvocationCount);
            throw new WebDriverBiDiException("error observer failure");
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

        // Both the original handler failure and the error observer's own failure are
        // captured, the latter without re-raising the error event.
        await secondCaptureTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Assert.Equal(1, Volatile.Read(ref errorObserverInvocationCount));
        Assert.Equal(2, Volatile.Read(ref capturedErrorCount));

        // A feedback loop would keep re-invoking the error observer and capturing further errors,
        // every one of which would surface as an extra inner exception on disconnect; the exact
        // count below is the deterministic negative check.

        // Only EventHandlerExceptionBehavior is set to Collect here, so both inner
        // exceptions surfacing on disconnect proves both failures were captured under
        // the event-handler category rather than any other.
        AggregateException exception = await Assert.ThrowsAnyAsync<AggregateException>(async () => await transport.DisconnectAsync(TestContext.Current.CancellationToken));
        Assert.Equal(2, exception.InnerExceptions.Count);
        Assert.Contains(exception.InnerExceptions, e => e.Message.Contains("original handler failure"));
        Assert.Contains(exception.InnerExceptions, e => e.Message.Contains("error observer failure"));
    }

    [Fact]
    public async Task TestRacedDrainAttributesLateFaultToConcreteEventName()
    {
        // A fault surfacing through a continuation attached by the raced-task drain in
        // WaitForCapturedTasksAsync is attributed to the concrete protocol event that
        // produced the invocation, the same as a fault reported through the
        // notification-time continuation — not to the generic observable's name.
        TaskCompletionSource bothCapturedTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource<EventObserverErrorInfo> reportedErrorTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource handlerGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int observedEventCount = 0;
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        transport.RegisterEventMessage<TestEventArgs>("protocol.event");
        transport.OnEventHandlerErrorOccurred.AddObserver(e => reportedErrorTaskCompletionSource.TrySetResult(e.ErrorInfo));
        EventObserver<EventReceivedEventArgs> observer = transport.OnEventReceived.AddObserver(
            async e =>
            {
                await handlerGate.Task;
                throw new WebDriverBiDiException("late handler failure");
            },
            ObservableEventHandlerOptions.RunHandlerAsynchronously);

        // Observers are notified in addition order, so when this second observer has seen
        // both events, the first observer's tasks for both events have been captured.
        transport.OnEventReceived.AddObserver(e =>
        {
            if (Interlocked.Increment(ref observedEventCount) == 2)
            {
                bothCapturedTaskCompletionSource.TrySetResult();
            }
        });
        observer.StartCapturingTasks();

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
        await connection.RaiseDataReceivedEventAsync(json);
        await bothCapturedTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        // The wait consumes one buffered task and auto-closes; the drain attaches a
        // reporting continuation to the surplus one.
        Task[] capturedTasks = await observer.WaitForCapturedTasksAsync(1, TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        _ = Assert.Single(capturedTasks);

        // Release the gate so both handler tasks fault late. The caller-owned task's
        // fault stays with the caller; the surplus task's fault is reported through the
        // drain-attached continuation, attributed to the concrete protocol event name.
        handlerGate.TrySetResult();
        EventObserverErrorInfo errorInfo = await reportedErrorTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Assert.Equal("protocol.event", errorInfo.ObservableEventName);
        Assert.Contains("late handler failure", errorInfo.Exception.Message);

        observer.Dispose();
        await transport.DisconnectAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TestExceptionInTransportEventReceivedCanTerminate()
    {
        TaskCompletionSource taskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection)
        {
            EventHandlerExceptionBehavior = TransportErrorBehavior.Terminate,
            AfterUnhandledErrorCaptured = () => taskCompletionSource.TrySetResult(),
        };
        transport.RegisterEventMessage<TestEventArgs>("protocol.event");
        transport.OnEventReceived.AddObserver(e => throw new WebDriverBiDiException("This is an unexpected exception"));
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
        await taskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        string commandName = "module.command";
        TestCommandParameters commandParameters = new(commandName);
        WebDriverBiDiException exception = await Assert.ThrowsAnyAsync<WebDriverBiDiException>(async () => await transport.SendCommandAsync(commandParameters, TestContext.Current.CancellationToken));
        Assert.Contains("protocol.event", exception.Message);
        Assert.IsType<WebDriverBiDiException>(exception.InnerException);
        Assert.Contains("This is an unexpected exception", exception.InnerException.Message);
    }

    [Fact]
    public async Task TestAsyncExceptionInTransportEventReceivedCanCollect()
    {
        TaskCompletionSource<bool> handlerCompleted = new(TaskCreationOptions.RunContinuationsAsynchronously);

        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection)
        {
            EventHandlerExceptionBehavior = TransportErrorBehavior.Collect,
        };
        transport.RegisterEventMessage<TestEventArgs>("protocol.event");
        transport.OnEventReceived.AddObserver(async e =>
        {
            try
            {
                await Task.Yield();
                throw new WebDriverBiDiException("This is an async unexpected exception");
            }
            finally
            {
                handlerCompleted.TrySetResult(true);
            }
        }, ObservableEventHandlerOptions.RunHandlerAsynchronously);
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
        await handlerCompleted.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        bool errorPropagated = await transport.WaitForCollectedEventHandlerExceptionAsync(TestTimeouts.SafetyBound, TransportErrorBehavior.Collect);
        Assert.True(errorPropagated);

        AggregateException exception = await Assert.ThrowsAnyAsync<AggregateException>(async () => await transport.DisconnectAsync(TestContext.Current.CancellationToken));
        Assert.Contains("Normal shutdown", exception.Message);
        Assert.IsType<WebDriverBiDiException>(exception.InnerException);
        Assert.Contains("This is an async unexpected exception", exception.InnerException.Message);
    }

    [Fact]
    public async Task TestAsyncExceptionInTransportEventReceivedCanTerminate()
    {
        TaskCompletionSource<bool> handlerCompleted = new(TaskCreationOptions.RunContinuationsAsynchronously);

        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection)
        {
            EventHandlerExceptionBehavior = TransportErrorBehavior.Terminate,
        };
        transport.RegisterEventMessage<TestEventArgs>("protocol.event");
        transport.OnEventReceived.AddObserver(async e =>
        {
            try
            {
                await Task.Yield();
                throw new WebDriverBiDiException("This is an async unexpected exception");
            }
            finally
            {
                handlerCompleted.TrySetResult(true);
            }
        }, ObservableEventHandlerOptions.RunHandlerAsynchronously);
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
        await handlerCompleted.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        bool errorPropagated = await transport.WaitForCollectedEventHandlerExceptionAsync(TestTimeouts.SafetyBound, TransportErrorBehavior.Terminate);
        Assert.True(errorPropagated);

        string commandName = "module.command";
        TestCommandParameters commandParameters = new(commandName);
        WebDriverBiDiException exception = await Assert.ThrowsAnyAsync<WebDriverBiDiException>(async () => await transport.SendCommandAsync(commandParameters, TestContext.Current.CancellationToken));
        Assert.Contains("protocol.event", exception.Message);
        Assert.IsType<WebDriverBiDiException>(exception.InnerException);
        Assert.Contains("This is an async unexpected exception", exception.InnerException.Message);
    }

    [Fact]
    public async Task TestConnectDiscardsErrorsThatAroseBeforeIt()
    {
        const string earlyMessage = "logged before the session";
        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection)
        {
            EventHandlerExceptionBehavior = TransportErrorBehavior.Terminate,
        };
        transport.OnLogMessage.AddObserver(e =>
        {
            if (e.Message == earlyMessage)
            {
                throw new WebDriverBiDiException("This is an unexpected exception");
            }
        });
        await connection.RaiseLogMessageEventAsync(earlyMessage, WebDriverBiDiLogLevel.Warn);
        Assert.True(await transport.WaitForCollectedEventHandlerExceptionAsync(TestTimeouts.SafetyBound, TransportErrorBehavior.Terminate));

        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        // An error still held would end the session here instead.
        _ = await transport.SendCommandAsync(new TestCommandParameters("module.command"), TestContext.Current.CancellationToken);
        Assert.Equal(TransportState.Connected, transport.State);
    }

    [Fact]
    [Trait("Rule", "T-51")]
    public async Task TestFailureOfACaptureUnhandledErrorOverrideIsLoggedAndTheErrorIsStillCollected()
    {
        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection)
        {
            CaptureFailure = new InvalidOperationException("override failure"),
            DeserializeThrowCount = 1,
            ProtocolErrorBehavior = TransportErrorBehavior.Collect,
        };
        LogRecorder logs = new(transport.OnLogMessage, entry => entry.Level == WebDriverBiDiLogLevel.Warn);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        await connection.RaiseDataReceivedEventAsync("{}");
        AggregateException caught = await Assert.ThrowsAsync<AggregateException>(async () => await transport.DisconnectAsync(TestContext.Current.CancellationToken));

        Assert.Equal("Simulated deserialization failure", Assert.Single(caught.InnerExceptions).Message);
        Assert.Contains("Unexpected exception from an override of CaptureUnhandledError: override failure", logs.Messages);
    }

    [Fact]
    public async Task TestMessageProcessingLoopContinuesAfterUnhandledException()
    {
        string commandName = "module.command";

        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection)
        {
            ProtocolErrorBehavior = TransportErrorBehavior.Collect,
        };
        LogRecorder logs = new(transport.OnLogMessage);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        transport.DeserializeThrowCount = 1;

        TestCommandParameters commandParameters = new(commandName);
        Command command = await transport.SendCommandAsync(commandParameters, TestContext.Current.CancellationToken);

        await connection.RaiseDataReceivedEventAsync("this message will cause the exception");

        string responseJson = """
                              {
                                "type": "success",
                                "id": 1,
                                "result": {
                                  "value": "response value"
                                }
                              }
                              """;
        Task responseTask = Task.Run(async () => await connection.RaiseDataReceivedEventAsync(responseJson), TestContext.Current.CancellationToken);

        bool commandCompleted = await command.WaitForCompletionAsync(DeadlockDetectionTimeout, TestContext.Current.CancellationToken);
        Assert.True(commandCompleted);

        // Awaited here so that a fault inside the Task is reported as itself rather
        // than as whichever assertion below fails first.
        await responseTask;

        bool hasResult = command.TryGetResult(out CommandResult? commandResult);
        Assert.True(hasResult);
        Assert.NotNull(commandResult);

        Assert.False(commandResult.IsError);
        Assert.IsType<TestCommandResult>(commandResult);
        await logs.WaitForAsync(log => log.Message.Contains("Unexpected error in message processing loop")
                   && log.Message.Contains("Simulated deserialization failure")
                   && log.Level == WebDriverBiDiLogLevel.Error, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TestMessageProcessingLoopExceptionCapturedAsUnhandledError()
    {
        TaskCompletionSource taskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection)
        {
            ProtocolErrorBehavior = TransportErrorBehavior.Collect,
        };
        transport.OnLogMessage.AddObserver(e =>
        {
            if (e.Level == WebDriverBiDiLogLevel.Error)
            {
                taskCompletionSource.TrySetResult();
            }

            return Task.CompletedTask;
        });
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        transport.DeserializeThrowCount = 1;
        await connection.RaiseDataReceivedEventAsync("this message will cause the exception");
        await taskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        AggregateException exception = await Assert.ThrowsAnyAsync<AggregateException>(async () => await transport.DisconnectAsync(TestContext.Current.CancellationToken));
        Assert.Contains("Normal shutdown", exception.Message);
        Assert.IsType<InvalidOperationException>(exception.InnerException);
        Assert.Contains("Simulated deserialization failure", exception.InnerException.Message);
    }

    [Theory]
    [InlineData("Transport connecting")]
    [InlineData("Discarded 1 message(s) that arrived before the transport connected")]
    [InlineData("Transport disconnected")]
    public async Task TestFailureOfLogObserverDuringAnOperationIsCollected(string messagePrefix)
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection)
        {
            EventHandlerExceptionBehavior = TransportErrorBehavior.Collect,
        };
        transport.OnLogMessage.AddObserver(e =>
        {
            if (e.Message.StartsWith(messagePrefix, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("log observer failure");
            }
        });
        await connection.RaiseDataReceivedEventAsync("""{ "type": "event", "method": "protocol.event", "params": { "paramName": "paramValue" } }""");
        await transport.ConnectAsync("ws://localhost", cancellationToken);

        AggregateException exception = await Assert.ThrowsAsync<AggregateException>(async () => await transport.DisconnectAsync(cancellationToken));
        Assert.Equal("log observer failure", Assert.Single(exception.InnerExceptions).Message);
    }

    [Fact]
    public async Task TestCollectedExceptionsAreSurfacedOnDisconnectAfterRemoteDisconnect()
    {
        // Regression test: Collect-mode errors captured during the session must still be
        // surfaced when the connection is later torn down by a remote disconnect rather
        // than an explicit StopAsync/DisconnectAsync call.
        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection)
        {
            DeserializeThrowCount = 1,
            ProtocolErrorBehavior = TransportErrorBehavior.Collect,
        };

        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        await connection.RaiseDataReceivedEventAsync("{}");
        bool faultCaptured = await transport.WaitForCollectedEventHandlerExceptionAsync(
            TestTimeouts.SafetyBound,
            TransportErrorBehavior.Collect);
        if (!faultCaptured)
        {
            throw new XunitException("the transport should collect the failure before the safety timeout");
        }

        // The remote end closes the connection before the caller ever calls DisconnectAsync.
        await connection.RaiseRemoteDisconnectedEventAsync();

        // A subsequent call to DisconnectAsync (as BiDiDriver.StopAsync would make) must
        // still surface the collected exception.
        AggregateException? caught = await Assert.ThrowsAsync<AggregateException>(
            async () => await transport.DisconnectAsync(TestContext.Current.CancellationToken));

        Assert.NotNull(caught);
        Assert.Equal("Simulated deserialization failure", Assert.Single(caught.InnerExceptions).Message);
    }

    [Fact]
    public async Task TestDisconnectAfterConnectionLossThrowsErrorsOfMessagesStillBeingProcessed()
    {
        // The reader goes on processing what was received before the loss, and what it collects then belongs to the
        // session as well. The handler is held until the disconnect either waits for the reader or returns early.
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TaskCompletionSource handling = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection)
        {
            EventHandlerExceptionBehavior = TransportErrorBehavior.Collect,
        };
        Task waiting = ObserveWaitForReader(transport);
        AddFailingHandler(transport, handling, release.Task);
        await transport.ConnectAsync("ws://localhost", cancellationToken);
        await RaiseUnknownMessagesAsync(connection, 3);
        await handling.Task.WaitAsync(DeadlockDetectionTimeout, cancellationToken);

        await connection.RaiseRemoteDisconnectedEventAsync();
        Task disconnectTask = transport.DisconnectAsync(cancellationToken);
        await Task.WhenAny(waiting, disconnectTask).WaitAsync(DeadlockDetectionTimeout, cancellationToken);
        release.TrySetResult();

        AggregateException exception = await Assert.ThrowsAsync<AggregateException>(async () => await disconnectTask.WaitAsync(DeadlockDetectionTimeout, cancellationToken));
        Assert.Equal(["failure 1", "failure 2", "failure 3"], exception.InnerExceptions.Select(e => e.Message));
    }

    [Fact]
    [Trait("Rule", "T-24")]
    [Trait("Rule", "T-31")]
    public async Task TestDisconnectFromConnectionLostObserverThrowsTheCollectedErrorsAtOnce()
    {
        // The session is over, so the observer waits for nothing. The clock never advances, so a wait would not end.
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TaskCompletionSource<Exception?> disconnected = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        TestTransport transport = new(connection, new TestTimeProvider())
        {
            EventHandlerExceptionBehavior = TransportErrorBehavior.Collect,
        };
        AddFailingHandler(transport, new TaskCompletionSource(), Task.CompletedTask);
        transport.OnConnectionLost.AddObserver(async _ => disconnected.TrySetResult(await Record.ExceptionAsync(async () => await transport.DisconnectAsync(cancellationToken))));
        await transport.ConnectAsync("ws://localhost", cancellationToken);
        await RaiseUnknownMessagesAsync(connection, 1);

        await connection.RaiseRemoteDisconnectedEventAsync();
        Exception? exception = await disconnected.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);

        Assert.Equal("failure 1", Assert.Single(Assert.IsType<AggregateException>(exception).InnerExceptions).Message);
        await transport.DisposeAsync();
    }

    [Fact]
    public async Task TestDisconnectAfterConnectionLossStopsWaitingForAStuckHandlerAtShutdownTimeout()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TaskCompletionSource handling = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestTimeProvider timeProvider = new();
        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection, timeProvider)
        {
            ShutdownTimeout = TimeSpan.FromSeconds(10),
        };
        LogRecorder logMessages = new(transport.OnLogMessage);
        AddFailingHandler(transport, handling, release.Task);
        await transport.ConnectAsync("ws://localhost", cancellationToken);
        await RaiseUnknownMessagesAsync(connection, 1);
        await handling.Task.WaitAsync(DeadlockDetectionTimeout, cancellationToken);
        await connection.RaiseRemoteDisconnectedEventAsync();

        Task disconnectTask = transport.DisconnectAsync(cancellationToken);
        await timeProvider.AdvanceUntilCompletedAsync(disconnectTask, transport.ShutdownTimeout + TimeSpan.FromMilliseconds(1), cancellationToken);
        await disconnectTask;
        release.TrySetResult();

        await logMessages.WaitForAsync(log => log.Message.StartsWith("Timed out waiting for message processing to complete", StringComparison.Ordinal), cancellationToken);
    }

    [Fact]
    public async Task TestCancelingDisconnectAfterConnectionLossLeavesCollectedErrorsForALaterDisconnect()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TaskCompletionSource handling = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection)
        {
            EventHandlerExceptionBehavior = TransportErrorBehavior.Collect,
        };
        Task waiting = ObserveWaitForReader(transport);
        AddFailingHandler(transport, handling, release.Task);
        await transport.ConnectAsync("ws://localhost", cancellationToken);
        await RaiseUnknownMessagesAsync(connection, 2);
        await handling.Task.WaitAsync(DeadlockDetectionTimeout, cancellationToken);
        await connection.RaiseRemoteDisconnectedEventAsync();

        using CancellationTokenSource callerTokenSource = new();
        Task canceledDisconnectTask = transport.DisconnectAsync(callerTokenSource.Token);
        await Task.WhenAny(waiting, canceledDisconnectTask).WaitAsync(DeadlockDetectionTimeout, cancellationToken);
        callerTokenSource.Cancel();
        OperationCanceledException canceledException = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await canceledDisconnectTask.WaitAsync(DeadlockDetectionTimeout, cancellationToken));
        Assert.Equal(callerTokenSource.Token, canceledException.CancellationToken);

        Task laterDisconnectTask = transport.DisconnectAsync(cancellationToken);
        release.TrySetResult();
        AggregateException exception = await Assert.ThrowsAsync<AggregateException>(() => laterDisconnectTask.WaitAsync(DeadlockDetectionTimeout, cancellationToken));
        Assert.Equal(["failure 1", "failure 2"], exception.InnerExceptions.Select(e => e.Message));
    }

    [Fact]
    [Trait("Rule", "T-33")]
    public async Task TestCommandAfterTerminalErrorAndConnectionLossWaitsForTheSessionToEnd()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TaskCompletionSource handling = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int messageCount = 0;
        TestTimeProvider timeProvider = new();
        TestWebSocketConnection connection = new(timeProvider);
        await using TestTransport transport = new(connection, timeProvider)
        {
            EventHandlerExceptionBehavior = TransportErrorBehavior.Terminate,
        };
        transport.OnUnknownMessageReceived.AddObserver(async _ =>
        {
            if (Interlocked.Increment(ref messageCount) == 1)
            {
                throw new WebDriverBiDiException("terminal failure");
            }

            handling.TrySetResult();
            await release.Task;
        });
        await transport.ConnectAsync("ws://localhost", cancellationToken);
        await RaiseUnknownMessagesAsync(connection, 2);
        await handling.Task.WaitAsync(DeadlockDetectionTimeout, cancellationToken);
        await connection.RaiseRemoteDisconnectedEventAsync();

        try
        {
            // The handler is never released, so only the time limit of the ending lets the command go on.
            Task<Command> sendTask = transport.SendCommandAsync(new TestCommandParameters("module.command"), cancellationToken);
            Assert.False(sendTask.IsCompleted);
            await timeProvider.AdvanceUntilCompletedAsync(sendTask, transport.ShutdownTimeout, cancellationToken);
            WebDriverBiDiException exception = await Assert.ThrowsAsync<WebDriverBiDiException>(() => sendTask);
            Assert.Equal("terminal failure", exception.InnerException?.Message);
            Assert.Equal(TransportState.Disconnected, transport.State);
        }
        finally
        {
            release.TrySetResult();
        }
    }

    [Fact]
    public async Task TestExceptionInErrorEventHandlerIsIgnoredByDefault()
    {
        TaskCompletionSource taskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        Assert.Equal(TransportErrorBehavior.Ignore, transport.EventHandlerExceptionBehavior);
        transport.OnUnexpectedErrorReceived.AddObserver(e =>
        {
            taskCompletionSource.TrySetResult();
            throw new WebDriverBiDiException("Error handler exception");
        });
        string json = """
                      {
                        "type": "error",
                        "id": null,
                        "error": "unknown error",
                        "message": "This is a test error message"
                      }
                      """;
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        await connection.RaiseDataReceivedEventAsync(json);
        await taskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        // Ignored means neither effect of the other behaviors: the transport is not
        // terminated (a command is still accepted) and nothing is collected (disconnect
        // does not throw).
        await transport.SendCommandAsync(new TestCommandParameters("module.command"), TestContext.Current.CancellationToken);
        Exception? disconnectException = await Record.ExceptionAsync(async () => await transport.DisconnectAsync(TestContext.Current.CancellationToken));
        Assert.Null(disconnectException);
    }

    [Fact]
    public async Task TestExceptionInErrorEventHandlerCanCollect()
    {
        TaskCompletionSource taskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection)
        {
            EventHandlerExceptionBehavior = TransportErrorBehavior.Collect,
        };
        transport.OnUnexpectedErrorReceived.AddObserver(e =>
        {
            taskCompletionSource.TrySetResult();
            throw new WebDriverBiDiException("Error handler exception");
        });
        string json = """
                      {
                        "type": "error",
                        "id": null,
                        "error": "unknown error",
                        "message": "This is a test error message"
                      }
                      """;
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        await connection.RaiseDataReceivedEventAsync(json);
        await taskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        AggregateException exception = await Assert.ThrowsAnyAsync<AggregateException>(async () => await transport.DisconnectAsync(TestContext.Current.CancellationToken));
        Assert.Contains("Normal shutdown", exception.Message);
        Assert.IsType<WebDriverBiDiException>(exception.InnerException);
        Assert.Contains("Error handler exception", exception.InnerException.Message);
    }

    [Fact]
    public async Task TestExceptionInErrorEventHandlerCanTerminate()
    {
        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection)
        {
            EventHandlerExceptionBehavior = TransportErrorBehavior.Terminate,
        };
        transport.OnUnexpectedErrorReceived.AddObserver(e =>
            throw new WebDriverBiDiException("Error handler exception"));
        string json = """
                      {
                        "type": "error",
                        "id": null,
                        "error": "unknown error",
                        "message": "This is a test error message"
                      }
                      """;
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        await connection.RaiseDataReceivedEventAsync(json);
        await transport.WaitForCollectedEventHandlerExceptionAsync(TestTimeouts.SafetyBound, TransportErrorBehavior.Terminate);

        string commandName = "module.command";
        TestCommandParameters commandParameters = new(commandName);
        WebDriverBiDiException exception = await Assert.ThrowsAnyAsync<WebDriverBiDiException>(async () => await transport.SendCommandAsync(commandParameters, TestContext.Current.CancellationToken));
        Assert.Contains("error event", exception.Message);
        Assert.IsType<WebDriverBiDiException>(exception.InnerException);
        Assert.Contains("Error handler exception", exception.InnerException.Message);
    }

    [Fact]
    public async Task TestExceptionInUnknownMessageHandlerIsIgnoredByDefault()
    {
        TaskCompletionSource taskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection)
        {
            AfterUnhandledErrorCaptured = () => taskCompletionSource.TrySetResult(),
        };
        Assert.Equal(TransportErrorBehavior.Ignore, transport.EventHandlerExceptionBehavior);
        Assert.Equal(TransportErrorBehavior.Ignore, transport.UnknownMessageBehavior);
        transport.OnUnknownMessageReceived.AddObserver(e =>
        {
            throw new WebDriverBiDiException("Unknown message handler exception");
        });
        string json = """
                      {
                        "type": "unknown"
                      }
                      """;
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        await connection.RaiseDataReceivedEventAsync(json);
        await taskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        // Ignored means neither effect of the other behaviors: the transport is not
        // terminated (a command is still accepted) and nothing is collected (disconnect
        // does not throw).
        await transport.SendCommandAsync(new TestCommandParameters("module.command"), TestContext.Current.CancellationToken);
        Exception? disconnectException = await Record.ExceptionAsync(async () => await transport.DisconnectAsync(TestContext.Current.CancellationToken));
        Assert.Null(disconnectException);
    }

    [Fact]
    public async Task TestExceptionInUnknownMessageHandlerCanCollect()
    {
        TaskCompletionSource taskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection)
        {
            EventHandlerExceptionBehavior = TransportErrorBehavior.Collect,
            AfterUnhandledErrorCaptured = () => taskCompletionSource.TrySetResult(),
        };
        transport.OnUnknownMessageReceived.AddObserver(e =>
        {
            throw new WebDriverBiDiException("Unknown message handler exception");
        });
        string json = """
                      {
                        "type": "unknown"
                      }
                      """;
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        await connection.RaiseDataReceivedEventAsync(json);
        await taskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        AggregateException exception = await Assert.ThrowsAnyAsync<AggregateException>(async () => await transport.DisconnectAsync(TestContext.Current.CancellationToken));
        Assert.Contains("Normal shutdown", exception.Message);
        Assert.IsType<WebDriverBiDiException>(exception.InnerException);
        Assert.Contains("Unknown message handler exception", exception.InnerException.Message);
    }

    [Fact]
    public async Task TestExceptionInUnknownMessageHandlerCanTerminate()
    {
        TaskCompletionSource taskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection)
        {
            EventHandlerExceptionBehavior = TransportErrorBehavior.Terminate,
            AfterUnhandledErrorCaptured = () => taskCompletionSource.TrySetResult(),
        };
        transport.OnUnknownMessageReceived.AddObserver(e =>
        {
            throw new WebDriverBiDiException("Unknown message handler exception");
        });
        string json = """
                      {
                        "type": "unknown"
                      }
                      """;
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        await connection.RaiseDataReceivedEventAsync(json);
        await taskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        string commandName = "module.command";
        TestCommandParameters commandParameters = new(commandName);
        WebDriverBiDiException exception = await Assert.ThrowsAnyAsync<WebDriverBiDiException>(async () => await transport.SendCommandAsync(commandParameters, TestContext.Current.CancellationToken));
        Assert.Contains("unknown message event", exception.Message);
        Assert.IsType<WebDriverBiDiException>(exception.InnerException);
        Assert.Contains("Unknown message handler exception", exception.InnerException.Message);
    }

    [Fact]
    public async Task TestExceptionInLogMessageHandlerIsIgnoredByDefault()
    {
        TaskCompletionSource taskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection)
        {
            AfterUnhandledErrorCaptured = () => taskCompletionSource.TrySetResult(),
        };
        // This test asserts on Debug or Trace messages, which the default minimum level excludes.
        transport.LogLevel = WebDriverBiDiLogLevel.Trace;
        Assert.Equal(TransportErrorBehavior.Ignore, transport.EventHandlerExceptionBehavior);

        // Add the log observer after the connect to prevent capturing connection diagnostic messages.
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        transport.OnLogMessage.AddObserver(e =>
        {
            throw new WebDriverBiDiException("Log message handler exception");
        });

        // The command emits a log message before sending its data. A throwing log observer must
        // not fail the command that happened to emit the log message.
        Command command = await transport.SendCommandAsync(new TestCommandParameters("module.command"), TestContext.Current.CancellationToken);
        Assert.NotNull(command);
        await taskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        // Ignored means neither effect of the other behaviors: the transport is not terminated
        // and nothing is collected, so disconnect does not throw.
        Exception? disconnectException = await Record.ExceptionAsync(async () => await transport.DisconnectAsync(TestContext.Current.CancellationToken));
        Assert.Null(disconnectException);
    }

    [Fact]
    public async Task TestExceptionInLogMessageHandlerCanCollect()
    {
        TaskCompletionSource taskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection)
        {
            EventHandlerExceptionBehavior = TransportErrorBehavior.Collect,
            AfterUnhandledErrorCaptured = () => taskCompletionSource.TrySetResult(),
        };

        // Add the log observer after the connect to prevent capturing connection diagnostic messages.
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        transport.OnLogMessage.AddObserver(e =>
        {
            throw new WebDriverBiDiException("Log message handler exception");
        });
        await connection.RaiseLogMessageEventAsync("test log message", WebDriverBiDiLogLevel.Warn);
        await taskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        AggregateException exception = await Assert.ThrowsAnyAsync<AggregateException>(async () => await transport.DisconnectAsync(TestContext.Current.CancellationToken));
        Assert.Contains("Normal shutdown", exception.Message);
        Assert.Contains(exception.InnerExceptions, innerException => innerException is WebDriverBiDiException && innerException.Message.Contains("Log message handler exception"));
    }

    [Fact]
    public async Task TestExceptionInLogMessageHandlerCanTerminate()
    {
        TaskCompletionSource taskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection)
        {
            EventHandlerExceptionBehavior = TransportErrorBehavior.Terminate,
            AfterUnhandledErrorCaptured = () => taskCompletionSource.TrySetResult(),
        };

        // Add the log observer after the connect to prevent capturing connection diagnostic messages.
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        transport.OnLogMessage.AddObserver(e =>
        {
            // Only once, as each failure would be one more error for the command to throw.
            if (e.Message == "test log message")
            {
                throw new WebDriverBiDiException("Log message handler exception");
            }
        });
        await connection.RaiseLogMessageEventAsync("test log message", WebDriverBiDiLogLevel.Warn);
        await taskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        TestCommandParameters commandParameters = new("module.command");
        WebDriverBiDiException exception = await Assert.ThrowsAnyAsync<WebDriverBiDiException>(async () => await transport.SendCommandAsync(commandParameters, TestContext.Current.CancellationToken));
        Assert.Contains("transport.logMessage", exception.Message);
    }

    [Fact]
    public async Task TestExceptionInLogMessageHandlerIsReportedAsEventHandlerError()
    {
        TaskCompletionSource<EventHandlerErrorOccurredEventArgs> taskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection);

        // Add the log observer after the connect to prevent capturing connection diagnostic messages.
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        transport.OnEventHandlerErrorOccurred.AddObserver(e =>
        {
            taskCompletionSource.TrySetResult(e);
            return Task.CompletedTask;
        });
        EventObserver<LogMessageEventArgs> throwingObserver = transport.OnLogMessage.AddObserver(
            e =>
            {
                throw new WebDriverBiDiException("Log message handler exception");
            },
            description: "throwing log observer");
        await connection.RaiseLogMessageEventAsync("test log message", WebDriverBiDiLogLevel.Warn);

        // The report identifies the observer that failed, as it does for an asynchronously-run handler.
        EventHandlerErrorOccurredEventArgs eventArgs = await taskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Assert.Equal("transport.logMessage", eventArgs.ErrorInfo.ObservableEventName);
        Assert.Equal(throwingObserver.Id, eventArgs.ErrorInfo.ObserverId);
        Assert.Equal("throwing log observer", eventArgs.ErrorInfo.ObserverDescription);
        Assert.False(eventArgs.ErrorInfo.IsAsynchronousHandler);
        Assert.False(eventArgs.ErrorInfo.FaultOccurredAfterHandlerReturned);
        Assert.IsType<WebDriverBiDiException>(eventArgs.ErrorInfo.Exception);
        Assert.Contains("Log message handler exception", eventArgs.ErrorInfo.Exception.Message);
    }

    [Fact]
    public async Task TestSynchronousConnectionLogObserverFailureDoesNotPropagateIntoTheConnection()
    {
        // A failing observer of the connection's own log event is reported like any other observer, through the
        // transport's EventHandlerExceptionBehavior, rather than propagating into whatever connection operation
        // raised the log message, such as a send or the receive loop.
        TaskCompletionSource<EventHandlerErrorOccurredEventArgs> errorReported = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        transport.OnEventHandlerErrorOccurred.AddObserver(e =>
        {
            errorReported.TrySetResult(e);
            return Task.CompletedTask;
        });
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        EventObserver<LogMessageEventArgs> failingObserver = connection.OnLogMessage.AddObserver(
            e =>
            {
                throw new InvalidOperationException("connection log observer failure");
            },
            description: "failing connection log observer");

        // The connection's own logging completes, rather than throwing the observer's exception.
        await connection.RaiseLogMessageEventAsync("connection log message", WebDriverBiDiLogLevel.Warn);

        EventHandlerErrorOccurredEventArgs eventArgs = await errorReported.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Assert.Equal(failingObserver.Id, eventArgs.ErrorInfo.ObserverId);
        Assert.Equal("failing connection log observer", eventArgs.ErrorInfo.ObserverDescription);
        Assert.Equal("connection log observer failure", eventArgs.ErrorInfo.Exception.Message);
        await transport.DisconnectAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TestExceptionInLogMessageHandlerDuringMessageProcessingIsNotProtocolError()
    {
        TaskCompletionSource taskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

        TestWebSocketConnection connection = new();

        // Collecting protocol errors while ignoring event handler exceptions proves the
        // categorization of the failure: were the log observer's exception captured as a
        // protocol error, the disconnect below would throw it.
        await using TestTransport transport = new(connection)
        {
            ProtocolErrorBehavior = TransportErrorBehavior.Collect,
            EventHandlerExceptionBehavior = TransportErrorBehavior.Ignore,
            AfterUnhandledErrorCaptured = () => taskCompletionSource.TrySetResult(),
        };
        // This test asserts on Debug or Trace messages, which the default minimum level excludes.
        transport.LogLevel = WebDriverBiDiLogLevel.Trace;

        // Add the log observer after the connect to prevent capturing connection diagnostic messages.
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        transport.OnLogMessage.AddObserver(e =>
        {
            throw new WebDriverBiDiException("Log message handler exception");
        });

        // Processing a command response emits a log message from inside the message processing
        // loop. The loop must survive the throwing observer and complete the command.
        Command command = await transport.SendCommandAsync(new TestCommandParameters("module.command"), TestContext.Current.CancellationToken);
        string json = """
                      {
                        "type": "success",
                        "id": 1,
                        "result": {
                          "value": "response value"
                        }
                      }
                      """;
        await connection.RaiseDataReceivedEventAsync(json);
        bool commandCompleted = await command.WaitForCompletionAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Assert.True(commandCompleted);
        await taskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Exception? disconnectException = await Record.ExceptionAsync(async () => await transport.DisconnectAsync(TestContext.Current.CancellationToken));
        Assert.Null(disconnectException);
    }

    [Fact]
    public async Task TestUnknownMessageCanCollect()
    {
        TaskCompletionSource captured = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection)
        {
            UnknownMessageBehavior = TransportErrorBehavior.Collect,
            AfterUnhandledErrorCaptured = () => captured.TrySetResult(),
        };
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        // Valid JSON that matches no protocol message shape.
        await connection.RaiseDataReceivedEventAsync("""{"someProperty":"someValue"}""");
        await captured.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        // Collect mode does not terminate the transport: commands still go through.
        await transport.SendCommandAsync(new TestCommandParameters("module.command"), TestContext.Current.CancellationToken);

        AggregateException exception = await Assert.ThrowsAnyAsync<AggregateException>(async () => await transport.DisconnectAsync(TestContext.Current.CancellationToken));
        Assert.Contains("Normal shutdown", exception.Message);
        WebDriverBiDiException inner = Assert.IsType<WebDriverBiDiException>(Assert.Single(exception.InnerExceptions));
        Assert.Contains("Received unknown message from protocol connection", inner.Message);
        Assert.Contains("someProperty", inner.Message);
    }

    [Fact]
    public async Task TestUnknownMessageCanCollectMultiple()
    {
        int capturedCount = 0;
        TaskCompletionSource bothCaptured = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection)
        {
            UnknownMessageBehavior = TransportErrorBehavior.Collect,
            AfterUnhandledErrorCaptured = () =>
            {
                if (Interlocked.Increment(ref capturedCount) == 2)
                {
                    bothCaptured.TrySetResult();
                }
            },
        };
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        await connection.RaiseDataReceivedEventAsync("""{"first":"unknown"}""");
        await connection.RaiseDataReceivedEventAsync("""{"second":"unknown"}""");
        await bothCaptured.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        AggregateException exception = await Assert.ThrowsAnyAsync<AggregateException>(async () => await transport.DisconnectAsync(TestContext.Current.CancellationToken));
        Assert.Equal(2, exception.InnerExceptions.Count);
        Assert.All(exception.InnerExceptions, e => Assert.IsType<WebDriverBiDiException>(e));
        Assert.Contains(exception.InnerExceptions, e => e.Message.Contains("\"first\""));
        Assert.Contains(exception.InnerExceptions, e => e.Message.Contains("\"second\""));
    }

    [Fact]
    public async Task TestUnknownMessageCanTerminate()
    {
        TaskCompletionSource captured = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection)
        {
            UnknownMessageBehavior = TransportErrorBehavior.Terminate,
            AfterUnhandledErrorCaptured = () => captured.TrySetResult(),
        };
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        await connection.RaiseDataReceivedEventAsync("""{"someProperty":"someValue"}""");
        await captured.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        // Terminate mode surfaces the error on the next command.
        WebDriverBiDiException exception = await Assert.ThrowsAnyAsync<WebDriverBiDiException>(async () => await transport.SendCommandAsync(new TestCommandParameters("module.command"), TestContext.Current.CancellationToken));
        Assert.Contains("Unknown message from connection", exception.Message);
        WebDriverBiDiException inner = Assert.IsType<WebDriverBiDiException>(exception.InnerException);
        Assert.Contains("Received unknown message from protocol connection", inner.Message);
    }

    [Fact]
    public async Task TestCollectedErrorsAreThrownByTheDisconnect()
    {
        TaskCompletionSource captured = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection)
        {
            UnknownMessageBehavior = TransportErrorBehavior.Collect,
            AfterUnhandledErrorCaptured = () => captured.TrySetResult(),
        };
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        await connection.RaiseDataReceivedEventAsync("""{"someProperty":"someValue"}""");
        await captured.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        AggregateException exception = await Assert.ThrowsAsync<AggregateException>(async () => await transport.DisconnectAsync(TestContext.Current.CancellationToken));
        Assert.Contains("someValue", Assert.Single(exception.InnerExceptions).Message);
    }

    [Fact]
    public async Task TestProtocolErrorInEventMessageCanCollect()
    {
        TaskCompletionSource captured = new(TaskCreationOptions.RunContinuationsAsynchronously);
        bool eventReceived = false;
        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection)
        {
            ProtocolErrorBehavior = TransportErrorBehavior.Collect,
            AfterUnhandledErrorCaptured = () => captured.TrySetResult(),
        };
        transport.RegisterEventMessage<TestEventArgs>("protocol.event");
        transport.OnEventReceived.AddObserver(e => eventReceived = true);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        // Structurally an event, but its params cannot be deserialized as TestEventArgs.
        await connection.RaiseDataReceivedEventAsync("""{"type":"event","method":"protocol.event","params":"not an object"}""");
        await captured.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.False(eventReceived);

        // Collect mode does not terminate the transport: commands still go through.
        await transport.SendCommandAsync(new TestCommandParameters("module.command"), TestContext.Current.CancellationToken);

        AggregateException exception = await Assert.ThrowsAnyAsync<AggregateException>(async () => await transport.DisconnectAsync(TestContext.Current.CancellationToken));
        Assert.Contains("Normal shutdown", exception.Message);
        Assert.Single(exception.InnerExceptions);
        Assert.NotNull(exception.InnerException);
    }

    [Fact]
    public async Task TestProtocolErrorInEventMessageCanTerminate()
    {
        TaskCompletionSource captured = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection)
        {
            ProtocolErrorBehavior = TransportErrorBehavior.Terminate,
            AfterUnhandledErrorCaptured = () => captured.TrySetResult(),
        };
        transport.RegisterEventMessage<TestEventArgs>("protocol.event");
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        await connection.RaiseDataReceivedEventAsync("""{"type":"event","method":"protocol.event","params":"not an object"}""");
        await captured.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        WebDriverBiDiException exception = await Assert.ThrowsAnyAsync<WebDriverBiDiException>(async () => await transport.SendCommandAsync(new TestCommandParameters("module.command"), TestContext.Current.CancellationToken));
        Assert.Contains("Invalid JSON in event message", exception.Message);
        Assert.Contains("protocol.event", exception.Message);
        Assert.NotNull(exception.InnerException);
    }

    [Fact]
    public async Task TestErrorRaisedForTransportFromAnotherTransportsReaderIsCollected()
    {
        // The session a flow belongs to is tracked per transport. A handler run by one transport's
        // reader that gives rise to an error in a second transport does not carry a session of the
        // second transport, so the error is collected by the second transport's current session.
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TestWebSocketConnection otherConnection = new();
        await using TestTransport otherTransport = new(otherConnection)
        {
            EventHandlerExceptionBehavior = TransportErrorBehavior.Collect,
        };
        // Only the message raised from the first transport's reader fails, so the connection's own log
        // messages, raised outside any reader, cannot supply the collected error this test looks for.
        Action<LogMessageEventArgs> throwingHandler = e =>
        {
            if (e.Message == "other connection log message")
            {
                throw new WebDriverBiDiException("other transport observer failure");
            }
        };
        otherConnection.OnLogMessage.AddObserver(throwingHandler, ObservableEventHandlerOptions.RunHandlerAsynchronously);
        await otherTransport.ConnectAsync("ws://localhost", cancellationToken);

        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        transport.RegisterEventMessage<TestEventArgs>("protocol.event");
        transport.OnEventReceived.AddObserver(async e => await otherConnection.RaiseLogMessageEventAsync("other connection log message", WebDriverBiDiLogLevel.Warn));
        await transport.ConnectAsync("ws://localhost", cancellationToken);

        await connection.RaiseDataReceivedEventAsync("""{ "type": "event", "method": "protocol.event", "params": { "paramName": "paramValue" } }""");
        Assert.True(await otherTransport.WaitForCollectedEventHandlerExceptionAsync(TestTimeouts.SafetyBound, TransportErrorBehavior.Collect));

        AggregateException exception = await Assert.ThrowsAnyAsync<AggregateException>(
            async () => await otherTransport.DisconnectAsync(cancellationToken));
        Assert.Contains(exception.InnerExceptions, inner => inner.Message.Contains("other transport observer failure"));
        await transport.DisconnectAsync(cancellationToken);
    }

    [Fact]
    public async Task TestAsynchronousObserverFaultOnConnectionEventIsReported()
    {
        // A fault raised after an asynchronously-run handler has already returned cannot propagate
        // to a caller. For the connection's own events it was previously observed and then
        // discarded; the transport now routes it through the same pipeline as a fault in an
        // observer of a transport or module event.
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);

        EventHandlerErrorOccurredEventArgs? reportedError = null;
        TaskCompletionSource errorReported = new(TaskCreationOptions.RunContinuationsAsynchronously);
        transport.OnEventHandlerErrorOccurred.AddObserver(e =>
        {
            reportedError = e;
            errorReported.TrySetResult();
        });

        // Declared explicitly as Action<T> so the handler binds to the overload that queues the
        // whole handler to the thread pool, making the throw a post-return fault of that task.
        Action<LogMessageEventArgs> throwingHandler = e => throw new InvalidOperationException("connection log observer failure");
        EventObserver<LogMessageEventArgs> observer = connection.OnLogMessage.AddObserver(
            throwingHandler,
            ObservableEventHandlerOptions.RunHandlerAsynchronously);

        await connection.RaiseLogMessageEventAsync("connection log message", WebDriverBiDiLogLevel.Warn);
        await errorReported.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.NotNull(reportedError);
        Assert.Equal(observer.Id, reportedError.ErrorInfo.ObserverId);
        Assert.Equal(connection.OnLogMessage.EventName, reportedError.ErrorInfo.ObservableEventName);
        Assert.True(reportedError.ErrorInfo.IsAsynchronousHandler);
        Assert.True(reportedError.ErrorInfo.FaultOccurredAfterHandlerReturned);
        InvalidOperationException exception = Assert.IsType<InvalidOperationException>(reportedError.ErrorInfo.Exception);
        Assert.Equal("connection log observer failure", exception.Message);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TestObserverFaultOnConnectionLossEventsIsReported(bool isRemoteClose)
    {
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        TaskCompletionSource<EventObserverErrorInfo> observerFailure = new(TaskCreationOptions.RunContinuationsAsynchronously);
        transport.OnEventHandlerErrorOccurred.AddObserver(e => observerFailure.TrySetResult(e.ErrorInfo));
        EventObserver<ConnectionErrorEventArgs> errorObserver = connection.OnConnectionError.AddObserver(e => throw new InvalidOperationException("error observer failure"));
        EventObserver<ConnectionDisconnectedEventArgs> disconnectObserver = connection.OnRemoteDisconnected.AddObserver(e => throw new InvalidOperationException("disconnect observer failure"));
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        if (isRemoteClose)
        {
            await connection.RaiseRemoteDisconnectedEventAsync();
        }
        else
        {
            await connection.RaiseConnectionErrorEventAsync(new WebDriverBiDiConnectionException("connection error"));
        }

        EventObserverErrorInfo errorInfo = await observerFailure.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Assert.Equal(isRemoteClose ? disconnectObserver.Id : errorObserver.Id, errorInfo.ObserverId);
        Assert.Equal(isRemoteClose ? connection.OnRemoteDisconnected.EventName : connection.OnConnectionError.EventName, errorInfo.ObservableEventName);
    }

    [Fact]
    public async Task TestAsynchronousObserverFaultOnConnectionEventIsReportedForObserverAddedBeforeTransport()
    {
        // The reporter is installed by the Transport constructor, which can run after a caller has
        // already added observers to the connection's events. Because the reporter is read when a
        // fault is reported rather than captured when an observer is added, an observer added
        // first is still covered.
        TestWebSocketConnection connection = new();

        Action<LogMessageEventArgs> throwingHandler = e => throw new InvalidOperationException("pre-existing observer failure");
        EventObserver<LogMessageEventArgs> observer = connection.OnLogMessage.AddObserver(
            throwingHandler,
            ObservableEventHandlerOptions.RunHandlerAsynchronously);

        await using Transport transport = new(connection);

        EventHandlerErrorOccurredEventArgs? reportedError = null;
        TaskCompletionSource errorReported = new(TaskCreationOptions.RunContinuationsAsynchronously);
        transport.OnEventHandlerErrorOccurred.AddObserver(e =>
        {
            reportedError = e;
            errorReported.TrySetResult();
        });

        await connection.RaiseLogMessageEventAsync("connection log message", WebDriverBiDiLogLevel.Warn);
        await errorReported.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.NotNull(reportedError);
        Assert.Equal(observer.Id, reportedError.ErrorInfo.ObserverId);
        InvalidOperationException exception = Assert.IsType<InvalidOperationException>(reportedError.ErrorInfo.Exception);
        Assert.Equal("pre-existing observer failure", exception.Message);
    }

    [Fact]
    public async Task TestAsynchronousObserverFaultOnConnectionEventIsCollected()
    {
        // Being routed through the unhandled-error pipeline means the fault is governed by
        // EventHandlerExceptionBehavior, exactly as for transport and module events.
        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection)
        {
            EventHandlerExceptionBehavior = TransportErrorBehavior.Collect,
        };
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        Action<LogMessageEventArgs> throwingHandler = e => throw new WebDriverBiDiException("collected connection observer failure");
        connection.OnLogMessage.AddObserver(throwingHandler, ObservableEventHandlerOptions.RunHandlerAsynchronously);

        await connection.RaiseLogMessageEventAsync("connection log message", WebDriverBiDiLogLevel.Warn);
        Assert.True(await transport.WaitForCollectedEventHandlerExceptionAsync(TestTimeouts.SafetyBound, TransportErrorBehavior.Collect));

        AggregateException exception = await Assert.ThrowsAnyAsync<AggregateException>(
            async () => await transport.DisconnectAsync(TestContext.Current.CancellationToken));
        Assert.Contains(exception.InnerExceptions, inner => inner.Message.Contains("collected connection observer failure"));
    }

    [Fact]
    public async Task TestAsynchronousObserverFaultOnConnectionEventIsDiscardedWhenIgnored()
    {
        // Ignore is the default, so the fault is still observed (no UnobservedTaskException) but
        // is neither collected nor surfaced by the disconnect.
        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection);
        Assert.Equal(TransportErrorBehavior.Ignore, transport.EventHandlerExceptionBehavior);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        TaskCompletionSource errorReported = new(TaskCreationOptions.RunContinuationsAsynchronously);
        transport.OnEventHandlerErrorOccurred.AddObserver(e => errorReported.TrySetResult());

        Action<LogMessageEventArgs> throwingHandler = e => throw new WebDriverBiDiException("ignored connection observer failure");
        connection.OnLogMessage.AddObserver(throwingHandler, ObservableEventHandlerOptions.RunHandlerAsynchronously);

        await connection.RaiseLogMessageEventAsync("connection log message", WebDriverBiDiLogLevel.Warn);

        // The event still fires for observability; only the unhandled-error collection is skipped.
        await errorReported.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        await transport.DisconnectAsync(TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData(UnhandledErrorKind.ProtocolError, """{ "type": "event", "method": "protocol.event", "params": { "paramName": 1 } }""")]
    [InlineData(UnhandledErrorKind.UnknownMessage, """{ "unknown": "message" }""")]
    [InlineData(UnhandledErrorKind.UnexpectedError, """{ "type": "error", "id": null, "error": "unknown error", "message": "unexpected" }""")]
    [InlineData(UnhandledErrorKind.EventHandlerException, EventJson)]
    [Trait("Rule", "T-54")]
    public async Task TestOnlyAnIgnoredErrorIsLoggedAsIgnored(UnhandledErrorKind errorKind, string json)
    {
        string expectedPrefix = errorKind == UnhandledErrorKind.EventHandlerException
            ? "Ignored an exception from an event handler (event: protocol.event, observer: failing observer): handler failure"
            : $"Ignored an error ({errorKind}): ";

        LogMessageEventArgs ignored = Assert.Single(await GetMessagesOfIgnoredErrorsAsync(TransportErrorBehavior.Ignore, json));
        Assert.StartsWith(expectedPrefix, ignored.Message, StringComparison.Ordinal);
        Assert.Equal(WebDriverBiDiLogLevel.Warn, ignored.Level);
        Assert.Empty(await GetMessagesOfIgnoredErrorsAsync(TransportErrorBehavior.Collect, json));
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
    [Trait("Rule", "T-31")]
    [Trait("Rule", "T-32")]
    public async Task TestErrorThatArisesAfterAStopHasThrownIsLogged()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection, new TestTimeProvider())
        {
            EventHandlerExceptionBehavior = TransportErrorBehavior.Collect,
        };
        LogRecorder logs = new(transport.OnLogMessage, entry => entry.Level == WebDriverBiDiLogLevel.Warn);
        await transport.ConnectAsync(Url, cancellationToken);
        transport.CaptureEventHandlerError(new InvalidOperationException("first"));
        AggregateException exception = await Assert.ThrowsAsync<AggregateException>(async () => await transport.DisconnectAsync(cancellationToken));
        Assert.Equal("first", Assert.Single(exception.InnerExceptions).Message);

        transport.CaptureEventHandlerError(new InvalidOperationException("second"));

        await transport.DisconnectAsync(cancellationToken);
        await logs.WaitForAsync("An error (EventHandlerException) arose after the session had ended: second", cancellationToken);
    }

    [Fact]
    public async Task TestDisposalLogsAnErrorThatNoStopHasThrown()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TestTimeProvider timeProvider = new();
        TestWebSocketConnection connection = new();
        TestTransport transport = new(connection, timeProvider)
        {
            EventHandlerExceptionBehavior = TransportErrorBehavior.Collect,
        };
        BiDiDriver driver = new(TestTimeouts.SafetyBound, transport);
        LogRecorder warnings = new(driver.OnLogMessage, e => e.Level == WebDriverBiDiLogLevel.Warn);
        await driver.StartAsync(Url, cancellationToken);
        transport.CaptureEventHandlerError(new InvalidOperationException("simulated handler failure"));
        Task disposeTask = driver.DisposeAsync().AsTask();
        await timeProvider.AdvanceUntilCompletedAsync(disposeTask, transport.ShutdownTimeout, cancellationToken);
        await disposeTask;

        await warnings.FlushAsync(connection.RaiseLogMessageEventAsync, cancellationToken);
        Assert.Single(warnings.Messages, warning => warning.Contains("simulated handler failure", StringComparison.Ordinal));

        // Each error is reported once.
        await transport.DisconnectAsync(cancellationToken);
    }

    [Fact]
    public async Task TestStopAfterDisposalDoesNotThrowTheErrorsDisposalLogged()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TestTransport transport = new(new TestWebSocketConnection(), new TestTimeProvider())
        {
            EventHandlerExceptionBehavior = TransportErrorBehavior.Collect,
        };
        await transport.ConnectAsync(Url, cancellationToken);
        transport.CaptureEventHandlerError(new InvalidOperationException("simulated handler failure"));

        await transport.DisposeAsync();
        await transport.DisconnectAsync(cancellationToken);
    }

    [Fact]
    public async Task TestStopOverlappedByADisposalStillThrowsCollectedErrors()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TestTimeProvider timeProvider = new();
        StallingStopConnection connection = new(timeProvider);
        TestTransport transport = new(connection, timeProvider)
        {
            EventHandlerExceptionBehavior = TransportErrorBehavior.Collect,
        };
        await transport.ConnectAsync(Url, cancellationToken);
        InvalidOperationException collectedError = new("simulated handler failure");
        transport.CaptureEventHandlerError(collectedError);
        Task stopTask = transport.DisconnectAsync(cancellationToken);
        await connection.StopEntered.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);

        // The connection gives up the stop that stalls, which lets the stop and the disposal both finish.
        TimeSpan step = transport.ShutdownTimeout + connection.ShutdownTimeout;
        Task disposeTask = transport.DisposeAsync().AsTask();
        await timeProvider.AdvanceUntilCompletedAsync(disposeTask, step, cancellationToken);
        await disposeTask;
        connection.ReleaseStop.TrySetResult();

        AggregateException exception = await Assert.ThrowsAsync<AggregateException>(async () => await stopTask.WaitAsync(TestTimeouts.SafetyBound, cancellationToken));
        Assert.Same(collectedError, Assert.Single(exception.InnerExceptions));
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

    [Theory]
    [InlineData(ObservableEventHandlerOptions.RunHandlerSynchronously, TransportErrorBehavior.Ignore, 1, 0)]
    [InlineData(ObservableEventHandlerOptions.RunHandlerSynchronously, TransportErrorBehavior.Collect, 0, 2)]
    [InlineData(ObservableEventHandlerOptions.RunHandlerAsynchronously, TransportErrorBehavior.Ignore, 1, 0)]
    [InlineData(ObservableEventHandlerOptions.RunHandlerAsynchronously, TransportErrorBehavior.Collect, 0, 2)]
    [Trait("Rule", "E-17")]
    public async Task TestFailureOfAHandlerBeingToldOfAFailedLogHandlerIsNotReported(ObservableEventHandlerOptions handlerOptions, TransportErrorBehavior behavior, int expectedLogCount, int expectedCollectedCount)
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        List<string> reportedFailures = [];
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection) { EventHandlerExceptionBehavior = behavior };
        await transport.ConnectAsync(Url, cancellationToken);
        LogRecorder ignoredErrors = new(transport.OnLogMessage, e => e.Message.StartsWith("Ignored", StringComparison.Ordinal));
        transport.OnLogMessage.AddObserver(e =>
        {
            if (e.Message == "logged")
            {
                throw new InvalidOperationException("log handler failure");
            }
        });
        transport.OnEventHandlerErrorOccurred.AddObserver(_ => Task.FromException(new InvalidOperationException("error handler failure")), handlerOptions);
        transport.OnEventHandlerErrorOccurred.AddObserver(e => reportedFailures.Add(e.ErrorInfo.Exception.Message));

        await connection.RaiseLogMessageEventAsync("logged", WebDriverBiDiLogLevel.Warn);

        // A flush waits for what the first failure added, as it follows that in the queue.
        await ignoredErrors.FlushAsync(connection.RaiseLogMessageEventAsync, cancellationToken);
        await ignoredErrors.FlushAsync(connection.RaiseLogMessageEventAsync, cancellationToken);
        Assert.Equal(["log handler failure"], reportedFailures);
        Assert.Equal(expectedLogCount, ignoredErrors.Count());
        Exception? stopException = await Record.ExceptionAsync(() => transport.DisconnectAsync(cancellationToken));
        Assert.Equal(expectedCollectedCount, (stopException as AggregateException)?.InnerExceptions.Count ?? 0);
    }

    // Completes when the transport begins to wait for the session's reader.
    private static Task ObserveWaitForReader(Transport transport)
    {
        TaskCompletionSource waiting = new(TaskCreationOptions.RunContinuationsAsynchronously);
        transport.LogLevel = WebDriverBiDiLogLevel.Debug;
        transport.OnLogMessage.AddObserver(e =>
        {
            if (e.Message.StartsWith("Waiting for message processing to complete", StringComparison.Ordinal))
            {
                waiting.TrySetResult();
            }
        });
        return waiting.Task;
    }

    // Fails for every unknown message, numbering the failures. The first waits to be released.
    private static void AddFailingHandler(Transport transport, TaskCompletionSource handling, Task release)
    {
        int messageCount = 0;
        transport.OnUnknownMessageReceived.AddObserver(async _ =>
        {
            int messageNumber = Interlocked.Increment(ref messageCount);
            handling.TrySetResult();
            await release;
            throw new WebDriverBiDiException($"failure {messageNumber}");
        });
    }

    private static async Task RaiseUnknownMessagesAsync(TestWebSocketConnection connection, int count)
    {
        for (int i = 0; i < count; i++)
        {
            await connection.RaiseDataReceivedEventAsync("""{ "type": "invalid" }""");
        }
    }

    private static async Task<List<LogMessageEventArgs>> GetMessagesOfIgnoredErrorsAsync(TransportErrorBehavior behavior, string json)
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection)
        {
            ProtocolErrorBehavior = behavior,
            UnknownMessageBehavior = behavior,
            UnexpectedErrorBehavior = behavior,
            EventHandlerExceptionBehavior = behavior,
        };
        transport.RegisterEventMessage<TestEventArgs>("protocol.event");
        transport.OnEventReceived.AddObserver(_ => throw new InvalidOperationException("handler failure"), description: "failing observer");
        LogRecorder logs = new(transport.OnLogMessage, e => e.Message.StartsWith("Ignored", StringComparison.Ordinal));
        await transport.ConnectAsync(Url, cancellationToken);
        await connection.RaiseDataReceivedEventAsync(json);

        // The stop waits for the message to be processed, and for what that logs to be delivered.
        Exception? stopException = await Record.ExceptionAsync(() => transport.DisconnectAsync(cancellationToken));
        Assert.Equal(behavior == TransportErrorBehavior.Collect, stopException is AggregateException);
        return [.. logs];
    }

    private static bool IsReportOfUnthrownErrors(LogMessageEventArgs entry) => entry.Message.StartsWith("Errors of the session that no disconnect has thrown", StringComparison.Ordinal);
}
