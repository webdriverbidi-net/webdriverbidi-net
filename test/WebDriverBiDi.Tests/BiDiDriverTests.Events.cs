namespace WebDriverBiDi;

using System.Text;
using WebDriverBiDi.BrowsingContext;
using WebDriverBiDi.Protocol;
using WebDriverBiDi.TestUtilities;

/// <summary>
/// Tests of the events the driver raises, and of failures of their handlers.
/// </summary>
public partial class BiDiDriverTests
{
    [Fact]
    public async Task TestTransportDisconnectedIsRaisedWhenTheDriverIsStopped()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TaskCompletionSource<TransportDisconnectedEventArgs> disconnected = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(new TestWebSocketConnection()));
        driver.OnTransportDisconnected.AddObserver(e => disconnected.TrySetResult(e));
        await driver.StartAsync("ws://localhost", cancellationToken);

        await driver.StopAsync(cancellationToken);

        TransportDisconnectedEventArgs e = await disconnected.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
        Assert.Equal(TransportDisconnectReason.Stopped, e.Reason);
        Assert.Equal("driver.transportDisconnected", driver.OnTransportDisconnected.EventName);
    }

    [Fact]
    public async Task TestConnectionLossIsForwardedToTheDriver()
    {
        TaskCompletionSource<ConnectionLostEventArgs> lost = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);
        driver.OnConnectionLost.AddObserver(e => lost.TrySetResult(e));
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);

        await connection.RaiseRemoteDisconnectedEventAsync();
        ConnectionLostEventArgs args = await lost.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        await driver.DisposeAsync();

        Assert.Equal("Remote end closed the connection", args.Exception.Message);
        Assert.False(driver.IsStarted);
        Assert.Equal("driver.connectionLost", driver.OnConnectionLost.EventName);
    }

    [Fact]
    public async Task TestCanExecuteReceiveErrorWithoutCommand()
    {
        ErrorResult? response = null;
        TaskCompletionSource taskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);
        driver.OnUnexpectedErrorReceived.AddObserver(e =>
        {
            response = e.ErrorData;
            taskCompletionSource.TrySetResult();
        });
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);

        string errorJson = """
                           {
                             "type": "error",
                             "id": null,
                             "error": "unknown command",
                             "message": "This is a test error message"
                           }
                           """;
        await connection.RaiseDataReceivedEventAsync(errorJson);
        await taskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.NotNull(response);

        Assert.Equal(ErrorCode.UnknownCommand, response.ErrorCode);
        Assert.Equal("unknown command", response.ErrorType);
        Assert.Equal("This is a test error message", response.ErrorMessage);
    }

    [Fact]
    public async Task TestCanReceiveKnownEvent()
    {
        string receivedEvent = string.Empty;
        object? receivedData = null;
        TaskCompletionSource taskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

        string eventName = "module.event";
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);
        driver.RegisterEvent<TestEventArgs>(eventName, (e) => Task.CompletedTask);
        driver.OnEventReceived.AddObserver(e =>
        {
            receivedEvent = e.EventName;
            receivedData = e.EventData;
            taskCompletionSource.TrySetResult();
        });
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);

        string eventJson = """
                           {
                             "type": "event",
                             "method": "module.event",
                             "params": {
                               "paramName": "paramValue"
                             }
                           }
                           """;
        await connection.RaiseDataReceivedEventAsync(eventJson);
        await taskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.Equal(eventName, receivedEvent);
        Assert.NotNull(receivedData);
        Assert.IsType<TestEventArgs>(receivedData);

        TestEventArgs? convertedData = receivedData as TestEventArgs;
        Assert.NotNull(convertedData);
        Assert.Equal("paramValue", convertedData.ParamName);
    }

    [Fact]
    public async Task TestUnregisteredEventRaisesUnknownMessageEvent()
    {
        string receivedMessage = string.Empty;
        TaskCompletionSource taskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);
        driver.OnUnknownMessageReceived.AddObserver(e =>
        {
            receivedMessage = e.Message;
            taskCompletionSource.TrySetResult();
        });
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);

        string serialized = """
                            {
                              "type": "event",
                              "method": "module.event",
                              "params": {
                                "paramName": "paramValue"
                              }
                            }
                            """;
        await connection.RaiseDataReceivedEventAsync(serialized);
        await taskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Assert.Equal(serialized, receivedMessage);
    }

    [Fact]
    public async Task TestUnconformingDataRaisesUnknownMessageEvent()
    {
        string receivedMessage = string.Empty;
        TaskCompletionSource taskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);
        driver.OnUnknownMessageReceived.AddObserver(e =>
        {
            receivedMessage = e.Message;
            taskCompletionSource.TrySetResult();
        });
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);

        string serialized = """
                            {
                              "someProperty": "someValue",
                              "params": {
                                "thisMessage": "matches no protocol message"
                              }
                            }
                            """;
        await connection.RaiseDataReceivedEventAsync(serialized);
        await taskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Assert.Equal(serialized, receivedMessage);
    }

    [Fact]
    public async Task TestNotificationOfEventHandlerError()
    {
        EventObserverErrorInfo? errorInfo = null;
        TaskCompletionSource handlerFaultedTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource errorReportedTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);
        EventObserver<ContextCreatedEventArgs> browsingContextObserver = driver.BrowsingContext.OnContextCreated.AddObserver(async e =>
        {
            try
            {
                throw new InvalidOperationException("This is a test exception from an event handler");
            }
            finally
            {
                await Task.Yield();
                handlerFaultedTaskCompletionSource.TrySetResult();
            }
        }, ObservableEventHandlerOptions.RunHandlerAsynchronously, "Test observer");

        driver.OnEventHandlerErrorOccurred.AddObserver(e =>
        {
            errorInfo = e.ErrorInfo with { };
            errorReportedTaskCompletionSource.TrySetResult();
        });
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);

        string eventJson = """
                           {
                             "type": "event",
                             "method": "browsingContext.contextCreated",
                             "params": {
                               "context": "myContextId",
                               "clientWindow": "myClientWindowId",
                               "url": "http://example.com",
                               "originalOpener": "openerContext",
                               "userContext": "myUserContextId",
                               "hasPlannedNavigation": false,
                               "children": []
                             }
                           }
                           """;
        await connection.RaiseDataReceivedEventAsync(eventJson);
        await handlerFaultedTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        await errorReportedTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.NotNull(errorInfo);
        Assert.Equal(browsingContextObserver.Id, errorInfo.ObserverId);
        Assert.IsType<InvalidOperationException>(errorInfo.Exception);
        Assert.Equal("browsingContext.contextCreated", errorInfo.ObservableEventName);
        Assert.Equal("Test observer", errorInfo.ObserverDescription);
    }

    [Fact]
    public async Task TestSynchronousDriverObserverFailureIsReportedUnderTheDriverEvent()
    {
        // A failing synchronous observer of a driver-level event is reported under the name of the event it was
        // added to, as it would be were it run asynchronously, rather than under the transport event the driver
        // relays.
        TaskCompletionSource<EventObserverErrorInfo> errorReported = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
        driver.OnEventHandlerErrorOccurred.AddObserver(e =>
        {
            errorReported.TrySetResult(e.ErrorInfo);
            return Task.CompletedTask;
        });
        EventObserver<UnknownMessageReceivedEventArgs> failingObserver = driver.OnUnknownMessageReceived.AddObserver(
            e =>
            {
                throw new InvalidOperationException("driver observer failure");
            },
            description: "failing driver observer");
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);

        await connection.RaiseDataReceivedEventAsync("""{ "type": "unknown" }""");

        EventObserverErrorInfo errorInfo = await errorReported.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Assert.Equal("driver.unknownMessageReceived", errorInfo.ObservableEventName);
        Assert.Equal(failingObserver.Id, errorInfo.ObserverId);
        Assert.Equal("failing driver observer", errorInfo.ObserverDescription);
        Assert.False(errorInfo.IsAsynchronousHandler);
        await driver.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TestRacedCapturedTaskFaultIsReportedViaEventHandlerError()
    {
        // A handler task that is still in the capture buffer when a wait has collected all the tasks it asked for
        // is returned to no caller, and its fault was not to be reported while it was captured. The wait closes the
        // session, and must then arrange for the fault to surface through OnEventHandlerErrorOccurred.
        TaskCompletionSource allowFaultTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource bothEventsCapturedTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource<EventObserverErrorInfo> errorReportedTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);

        EventObserver<ContextCreatedEventArgs> observer = driver.BrowsingContext.OnContextCreated.AddObserver(
            async (ContextCreatedEventArgs e) =>
            {
                if (e.BrowsingContextId == "racedContextId")
                {
                    await allowFaultTaskCompletionSource.Task;
                    throw new InvalidOperationException("raced task fault");
                }
            },
            ObservableEventHandlerOptions.RunHandlerAsynchronously);

        // Events are delivered in order, so by the time this one arrives the tasks of both the others are captured.
        driver.BrowsingContext.OnContextDestroyed.AddObserver(e =>
        {
            bothEventsCapturedTaskCompletionSource.TrySetResult();
        });
        driver.OnEventHandlerErrorOccurred.AddObserver(e =>
        {
            errorReportedTaskCompletionSource.TrySetResult(e.ErrorInfo);
        });

        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);
        observer.StartCapturingTasks();
        await connection.RaiseDataReceivedEventAsync(CreateEventJson("browsingContext.contextCreated", "collectedContextId"));
        await connection.RaiseDataReceivedEventAsync(CreateEventJson("browsingContext.contextCreated", "racedContextId"));
        await connection.RaiseDataReceivedEventAsync(CreateEventJson("browsingContext.contextDestroyed", "destroyedContextId"));
        await bothEventsCapturedTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        // The wait takes the first task and closes the session, which leaves the second with no one to return it to.
        Task[] tasks = await observer.WaitForCapturedTasksAsync(1, TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        _ = Assert.Single(tasks);
        Assert.False(observer.IsCapturing);
        Assert.False(errorReportedTaskCompletionSource.Task.IsCompleted);

        allowFaultTaskCompletionSource.TrySetResult();
        EventObserverErrorInfo errorInfo = await errorReportedTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        InvalidOperationException ex = Assert.IsType<InvalidOperationException>(errorInfo.Exception);
        Assert.Equal("raced task fault", ex.Message);
        Assert.Equal("browsingContext.contextCreated", errorInfo.ObservableEventName);
        Assert.Equal(observer.Id, errorInfo.ObserverId);

        static string CreateEventJson(string eventName, string browsingContextId)
        {
            return $$"""
                {
                  "type": "event",
                  "method": "{{eventName}}",
                  "params": {
                    "context": "{{browsingContextId}}",
                    "clientWindow": "myClientWindowId",
                    "url": "http://example.com",
                    "originalOpener": null,
                    "userContext": "default",
                    "children": []
                  }
                }
                """;
        }
    }

    [Fact]
    public async Task TestAsyncFaultingObserverOfDriverEventHandlerErrorOccurredDoesNotCauseFeedbackLoop()
    {
        // The driver forwards the transport's error-occurred event into its own
        // OnEventHandlerErrorOccurred, so a failure in an observer of the driver's error
        // event must be captured without re-raising; re-raising would re-invoke the same
        // failing observer again in an unbounded feedback loop of error events.
        int errorObserverInvocationCount = 0;
        int capturedErrorCount = 0;
        TaskCompletionSource secondCaptureTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        TestTransport transport = new(connection)
        {
            AfterUnhandledErrorCaptured = () =>
            {
                if (Interlocked.Increment(ref capturedErrorCount) == 2)
                {
                    secondCaptureTaskCompletionSource.TrySetResult();
                }
            },
        };
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);
        driver.TransportConfiguration.EventHandlerExceptionBehavior = TransportErrorBehavior.Collect;
        driver.RegisterEvent<TestEventArgs>("module.event", (e) => Task.CompletedTask);
        driver.OnEventReceived.AddObserver(
            async e =>
            {
                await Task.Yield();
                throw new WebDriverBiDiException("original handler failure");
            },
            ObservableEventHandlerOptions.RunHandlerAsynchronously);
        driver.OnEventHandlerErrorOccurred.AddObserver(
            async e =>
            {
                Interlocked.Increment(ref errorObserverInvocationCount);
                await Task.Yield();
                throw new WebDriverBiDiException("error observer failure");
            },
            ObservableEventHandlerOptions.RunHandlerAsynchronously);

        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);
        string json = """
                      {
                        "type": "event",
                        "method": "module.event",
                        "params": {
                          "paramName": "paramValue"
                        }
                      }
                      """;
        await connection.RaiseDataReceivedEventAsync(json);
        await secondCaptureTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Assert.Equal(1, Volatile.Read(ref errorObserverInvocationCount));
        Assert.Equal(2, Volatile.Read(ref capturedErrorCount));

        // A feedback loop would keep re-invoking the error observer and capturing further errors,
        // every one of which would surface as an extra inner exception on stop; the exact count
        // below is the deterministic negative check.
        AggregateException exception = await Assert.ThrowsAnyAsync<AggregateException>(() => driver.StopAsync(TestContext.Current.CancellationToken));
        Assert.Equal(2, exception.InnerExceptions.Count);
        Assert.Contains(exception.InnerExceptions, e => e.Message.Contains("original handler failure"));
        Assert.Contains(exception.InnerExceptions, e => e.Message.Contains("error observer failure"));
    }

    [Fact]
    public async Task TestFaultingModuleEventDispatchStillNotifiesEventReceivedObservers()
    {
        // The module-level event dispatch and the driver-level OnEventReceived dispatch are
        // independent: a synchronous fault in the module dispatch must not prevent
        // OnEventReceived observers from being notified, and the fault is still surfaced
        // through EventHandlerExceptionBehavior.
        TaskCompletionSource eventReceivedTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);
        driver.TransportConfiguration.EventHandlerExceptionBehavior = TransportErrorBehavior.Collect;
        driver.RegisterEvent<TestEventArgs>("module.event", (e) => throw new WebDriverBiDiException("module dispatch failure"));
        driver.OnEventReceived.AddObserver(e => eventReceivedTaskCompletionSource.TrySetResult());

        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);
        string json = """
                      {
                        "type": "event",
                        "method": "module.event",
                        "params": {
                          "paramName": "paramValue"
                        }
                      }
                      """;
        await connection.RaiseDataReceivedEventAsync(json);

        // The OnEventReceived observer completing proves the second dispatch stage ran even
        // though the module dispatch faulted.
        await eventReceivedTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        AggregateException exception = await Assert.ThrowsAnyAsync<AggregateException>(() => driver.StopAsync(TestContext.Current.CancellationToken));
        Assert.Contains(exception.Flatten().InnerExceptions, e => e.Message.Contains("module dispatch failure"));
    }

    [Fact]
    public async Task TestFaultsInBothEventDispatchStagesAreBothSurfaced()
    {
        // When both the module-level dispatch and the driver-level OnEventReceived dispatch
        // fault for the same event, both faults are surfaced together rather than one masking
        // the other.
        TaskCompletionSource eventReceivedTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);
        driver.TransportConfiguration.EventHandlerExceptionBehavior = TransportErrorBehavior.Collect;
        driver.RegisterEvent<TestEventArgs>("module.event", (e) => throw new WebDriverBiDiException("module dispatch failure"));
        driver.OnEventReceived.AddObserver(e =>
        {
            eventReceivedTaskCompletionSource.TrySetResult();
            throw new WebDriverBiDiException("event received observer failure");
        });

        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);
        string json = """
                      {
                        "type": "event",
                        "method": "module.event",
                        "params": {
                          "paramName": "paramValue"
                        }
                      }
                      """;
        await connection.RaiseDataReceivedEventAsync(json);
        await eventReceivedTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        AggregateException exception = await Assert.ThrowsAnyAsync<AggregateException>(() => driver.StopAsync(TestContext.Current.CancellationToken));
        AggregateException flattened = exception.Flatten();
        Assert.Contains(flattened.InnerExceptions, e => e.Message.Contains("module dispatch failure"));
        Assert.Contains(flattened.InnerExceptions, e => e.Message.Contains("event received observer failure"));
    }

    [Fact]
    [Trait("Rule", "E-10")]
    [Trait("Rule", "E-12")]
    [Trait("Rule", "E-14")]
    public async Task TestObserversOfTheModuleAreCalledBeforeThoseOfTheDriverEvenIfOneFails()
    {
        List<string> calls = [];
        List<object> arguments = [];
        ScriptedConnection connection = new();
        BiDiDriver driver = new(TestTimeouts.SafetyBound, new ScriptedTransport(connection));
        LateModule module = new(driver);
        module.Register();

        // Added in the opposite order to the one in which they are called.
        driver.OnEventReceived.AddObserver(_ => calls.Add("driver"));
        module.OnCustomEvent.AddObserver(Fail);
        module.OnCustomEvent.AddObserver(e =>
        {
            calls.Add("module");
            arguments.Add(e);
        });
        await driver.StartAsync(Url, TestToken);

        await DeliverAsync(connection, EventJson);
        await WithinBoundAsync(driver.StopAsync(TestToken));

        Assert.Equal(["failing", "module", "driver"], calls);
        Assert.Same(arguments[0], arguments[1]);

        void Fail(TestEventArgs e)
        {
            calls.Add("failing");
            arguments.Add(e);
            throw new InvalidOperationException("handler failure");
        }
    }

    private static async Task<TrackingMemoryOwner> DeliverAsync(ScriptedConnection connection, string json)
    {
        TrackingMemoryOwner owner = new(Encoding.UTF8.GetBytes(json));
        await connection.DeliverAsync(owner, owner.Length);
        return owner;
    }
}
