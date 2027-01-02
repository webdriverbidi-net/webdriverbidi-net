namespace WebDriverBiDi.Protocol;

using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Diagnostics.Tracing;
using WebDriverBiDi.TestUtilities;

/// <summary>
/// Integration tests to verify EventSource instrumentation in Transport class.
/// These tests ensure the Transport emits appropriate events during its lifecycle.
/// </summary>
[Collection("EventSourceTests")]
public class TransportEventSourceIntegrationTests
{
    private const string EventJson = """{ "type": "event", "method": "protocol.event", "params": { "paramName": "paramValue" } }""";
    private const string Url = "ws://localhost";

    [Fact]
    public async Task TestEventsFromTwoTransportsCarryDifferentConnectionIds()
    {
        // The point of the identifiers: a process running two drivers produced indistinguishable
        // command lines, because command ids restart at 1 for each transport.
        using TestEventListener listener = new();
        TestWebSocketConnection firstConnection = new();
        TestWebSocketConnection secondConnection = new();
        await using Transport firstTransport = new(firstConnection);
        await using Transport secondTransport = new(secondConnection);

        await firstTransport.ConnectAsync("ws://localhost:9222", TestContext.Current.CancellationToken);
        await secondTransport.ConnectAsync("ws://localhost:9223", TestContext.Current.CancellationToken);
        await firstTransport.SendCommandAsync(new TestCommandParameters("session.status"), TestContext.Current.CancellationToken);
        await secondTransport.SendCommandAsync(new TestCommandParameters("session.status"), TestContext.Current.CancellationToken);

        List<EventWrittenEventArgs> sending = listener.GetEventsForEventName("CommandSending");
        Assert.Equal(2, sending.Count);

        // Same command id, told apart only by the connection the event names.
        Assert.Equal("1", sending[0].Payload![2]);
        Assert.Equal("1", sending[1].Payload![2]);
        Assert.NotEqual(sending[0].Payload![0], sending[1].Payload![0]);

        await firstTransport.DisconnectAsync(TestContext.Current.CancellationToken);
        await secondTransport.DisconnectAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TestEachTransportHasItsOwnConnectionIdAndSessionId()
    {
        using TestEventListener listener = new();
        await using Transport first = new(new TestWebSocketConnection());
        await using Transport second = new(new TestWebSocketConnection());

        await first.ConnectAsync("ws://localhost:9222", TestContext.Current.CancellationToken);
        await second.ConnectAsync("ws://localhost:9222", TestContext.Current.CancellationToken);

        List<EventWrittenEventArgs> started = listener.GetEventsForEventName("TransportStarted");
        Assert.Equal(2, started.Count);
        Assert.NotEqual(started[0].Payload![0], started[1].Payload![0]);
        Assert.NotEqual(started[0].Payload![1], started[1].Payload![1]);
    }

    [Fact]
    public async Task TestTransportEmitsConnectionOpeningAndOpenedEvents()
    {
        using TestEventListener listener = new();
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);

        await transport.ConnectAsync("ws://localhost:9222", TestContext.Current.CancellationToken);

        List<EventWrittenEventArgs> events = listener.GetEventsForEventName("ConnectionOpening", "ConnectionOpened", "TransportStarted");
        Assert.Equal(3, events.Count);

        Assert.Equal("ConnectionOpening", events[0].EventName);
        ReadOnlyCollection<object?>? payload0 = events[0].Payload;
        Assert.NotNull(payload0);
        Assert.Equal("ws://localhost:9222", payload0[2]);

        Assert.Equal("ConnectionOpened", events[1].EventName);
        ReadOnlyCollection<object?>? payload1 = events[1].Payload;
        Assert.NotNull(payload1);
        Assert.Equal("ws://localhost:9222", payload1[2]);

        Assert.Equal("TransportStarted", events[2].EventName);

        await transport.DisconnectAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TestTransportEmitsConnectionClosingAndClosedEvents()
    {
        using TestEventListener listener = new();
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);

        await transport.ConnectAsync("ws://localhost:9222", TestContext.Current.CancellationToken);
        listener.ClearEvents(); // Clear connection events

        await transport.DisconnectAsync(TestContext.Current.CancellationToken);

        List<EventWrittenEventArgs> events = listener.GetEventsForEventName("ConnectionClosing", "ConnectionClosed", "TransportStopped");
        Assert.Equal(3, events.Count);

        Assert.Equal("ConnectionClosing", events[0].EventName);
        ReadOnlyCollection<object?>? payload0 = events[0].Payload;
        Assert.NotNull(payload0);
        Assert.Equal("Normal shutdown", payload0[2]);

        Assert.Equal("ConnectionClosed", events[1].EventName);

        Assert.Equal("TransportStopped", events[2].EventName);
        ReadOnlyCollection<object?>? payload2 = events[2].Payload;
        Assert.NotNull(payload2);
        Assert.Equal("Normal shutdown", payload2[2]);

    }

    [Fact]
    public async Task TestTerminationReasonNamesTheErrorThatEndedTheSession()
    {
        TaskCompletionSource captured = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using TestEventListener listener = new();
        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection)
        {
            UnknownMessageBehavior = TransportErrorBehavior.Terminate,
            AfterUnhandledErrorCaptured = () => captured.TrySetResult(),
        };

        // The next command surfaces the error and ends the session.
        await transport.ConnectAsync("ws://localhost:9222", TestContext.Current.CancellationToken);
        await connection.RaiseDataReceivedEventAsync("""{"someProperty":"someValue"}""");
        await captured.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        await Assert.ThrowsAnyAsync<WebDriverBiDiException>(async () => await transport.SendCommandAsync(new TestCommandParameters("module.command"), TestContext.Current.CancellationToken));

        EventWrittenEventArgs stopped = Assert.Single(listener.GetEventsForEventName(TestTimeouts.SafetyBound, "TransportStopped"));
        Assert.NotNull(stopped.Payload);
        Assert.Equal("Unknown message from connection", stopped.Payload[2]);
    }

    [Fact]
    public async Task TestTerminationReasonIsNotTakenFromAnErrorBeforeTheSession()
    {
        using TestEventListener listener = new();
        await using TestTransport transport = new(new TestWebSocketConnection())
        {
            EventHandlerExceptionBehavior = TransportErrorBehavior.Terminate,
        };
        transport.CaptureEventHandlerError(new InvalidOperationException("Simulated early failure"));

        await transport.ConnectAsync("ws://localhost:9222", TestContext.Current.CancellationToken);
        await transport.DisconnectAsync(TestContext.Current.CancellationToken);

        EventWrittenEventArgs stopped = Assert.Single(listener.GetEventsForEventName(TestTimeouts.SafetyBound, "TransportStopped"));
        Assert.NotNull(stopped.Payload);
        Assert.Equal("Normal shutdown", stopped.Payload[2]);
    }

    [Fact]
    public async Task TestTransportEmitsCommandSendingAndCompletedEvents()
    {
        using TestEventListener listener = new();
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);

        await transport.ConnectAsync("ws://localhost:9222", TestContext.Current.CancellationToken);
        listener.ClearEvents(); // Clear connection events

        TestCommandParameters commandParameters = new("session.status");
        Command command = await transport.SendCommandAsync(commandParameters, TestContext.Current.CancellationToken);

        // Simulate response
        Task responseTask = Task.Run(
            async () =>
            {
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
            },
            TestContext.Current.CancellationToken);

        await command.WaitForCompletionAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        // Awaited so that a fault inside the Task is reported as itself rather
        // than as whichever assertion below fails first.
        await responseTask;

        // CommandCompleted is raised on the reader task; block for it (the signalled listener wakes as
        // soon as it fires) so the snapshot below deterministically contains it and the preceding
        // CommandSending rather than racing the reader task.
        listener.GetEventsForEventName(TestTimeouts.SafetyBound, "CommandCompleted");
        List<EventWrittenEventArgs> events = listener.GetEventsForEventName("CommandSending", "PendingCommandCount", "CommandCompleted");
        Assert.True(events.Count >= 2); // At least CommandSending and CommandCompleted

        EventWrittenEventArgs sendingEvent = events.First(e => e.EventName == "CommandSending");
        EventWrittenEventArgs completedEvent = events.First(e => e.EventName == "CommandCompleted");

        ReadOnlyCollection<object?>? sendingPayload = sendingEvent.Payload;
        Assert.NotNull(sendingPayload);
        Assert.Equal("1", sendingPayload[2]);
        Assert.Equal("session.status", sendingPayload[3]);

        ReadOnlyCollection<object?>? completedPayload = completedEvent.Payload;
        Assert.NotNull(completedPayload);
        Assert.Equal("1", completedPayload[2]);
        Assert.Equal("session.status", completedPayload[3]);
        Assert.IsType<long>(completedPayload[4]); // elapsed time

        await transport.DisconnectAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TestTransportEmitsCommandErrorEvent()
    {
        using TestEventListener listener = new();
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);

        await transport.ConnectAsync("ws://localhost:9222", TestContext.Current.CancellationToken);
        listener.ClearEvents(); // Clear connection events

        TestCommandParameters commandParameters = new("session.status");
        Command command = await transport.SendCommandAsync(commandParameters, TestContext.Current.CancellationToken);

        // Simulate error response
        Task responseTask = Task.Run(
            async () =>
            {
                string json = """
                            {
                                "type": "error",
                                "id": 1,
                                "error": "invalid session id",
                                "message": "Session not found"
                            }
                            """;
                await Task.Yield();
                await connection.RaiseDataReceivedEventAsync(json);
            },
            TestContext.Current.CancellationToken);

        await command.WaitForCompletionAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        // Awaited so that a fault inside the Task is reported as itself rather than as whichever assertion below fails first.
        await responseTask;

        // CommandError is raised on the reader task; block for it (the signalled listener wakes as soon
        // as it fires) rather than snapshotting immediately and racing.
        List<EventWrittenEventArgs> events = listener.GetEventsForEventName(TestTimeouts.SafetyBound, "CommandError");
        Assert.Single(events);

        EventWrittenEventArgs errorEvent = events[0];
        ReadOnlyCollection<object?>? errorPayload = errorEvent.Payload;
        Assert.NotNull(errorPayload);

        Assert.Equal("1", errorPayload[2]);
        Assert.Equal("session.status", errorPayload[3]);
        Assert.Equal("InvalidSessionId", errorPayload[4]);
        Assert.Equal("invalid session id", errorPayload[5]);
        Assert.Equal("Session not found", errorPayload[6]);

        await transport.DisconnectAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TestTransportEmitsCommandSendFailedEventWhenSendThrows()
    {
        using TestEventListener listener = new();
        TestWebSocketConnection connection = new()
        {
            SendWebSocketDataOverride = _ => throw new InvalidOperationException("Simulated send failure"),
        };
        await using Transport transport = new(connection);

        await transport.ConnectAsync("ws://localhost:9222", TestContext.Current.CancellationToken);
        listener.ClearEvents();

        TestCommandParameters commandParameters = new("session.status");
        Assert.Contains("Simulated send failure", (await Assert.ThrowsAnyAsync<InvalidOperationException>(async () => await transport.SendCommandAsync(commandParameters, TestContext.Current.CancellationToken))).Message);

        List<EventWrittenEventArgs> events = listener.GetEventsForEventName("CommandSending", "CommandSendFailed", "PendingCommandCount", "CommandCompleted", "CommandError");
        EventWrittenEventArgs sendingEvent = events.First(e => e.EventName == "CommandSending");
        EventWrittenEventArgs failedEvent = events.First(e => e.EventName == "CommandSendFailed");
        EventWrittenEventArgs countEvent = events.Last(e => e.EventName == "PendingCommandCount");

        ReadOnlyCollection<object?>? sendingPayload = sendingEvent.Payload;
        Assert.NotNull(sendingPayload);
        Assert.Equal("1", sendingPayload[2]);
        Assert.Equal("session.status", sendingPayload[3]);

        ReadOnlyCollection<object?>? failedPayload = failedEvent.Payload;
        Assert.NotNull(failedPayload);
        Assert.Equal("1", failedPayload[2]);
        Assert.Equal("session.status", failedPayload[3]);
        Assert.Equal(typeof(InvalidOperationException).FullName, failedPayload[4]);
        Assert.Equal("Simulated send failure", failedPayload[5]);
        Assert.IsType<long>(failedPayload[6]);

        ReadOnlyCollection<object?>? countPayload = countEvent.Payload;
        Assert.NotNull(countPayload);
        Assert.Equal(0, countPayload[2]);

        Assert.DoesNotContain(events, e => e.EventName == "CommandCompleted");
        Assert.DoesNotContain(events, e => e.EventName == "CommandError");

        await transport.DisconnectAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TestTransportEmitsCommandSendFailedEventWhenSendIsCanceled()
    {
        using TestEventListener listener = new();
        TaskCompletionSource taskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using CancellationTokenSource cancellationTokenSource = new();
        TestWebSocketConnection connection = new()
        {
            SendWebSocketDataOverride = async _ =>
            {
                taskCompletionSource.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationTokenSource.Token);
            },
        };
        Transport transport = new(connection);

        await transport.ConnectAsync("ws://localhost:9222", TestContext.Current.CancellationToken);
        listener.ClearEvents();

        TestCommandParameters commandParameters = new("session.status");
        Task<Command> sendTask = transport.SendCommandAsync(commandParameters, cancellationTokenSource.Token);
        await taskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        cancellationTokenSource.Cancel();

        // The write is never given the caller's token, so a write that is canceled has failed.
        await Assert.ThrowsAsync<WebDriverBiDiConnectionException>(async () => await sendTask);

        List<EventWrittenEventArgs> events = listener.GetEventsForEventName("CommandSending", "CommandSendFailed", "PendingCommandCount", "CommandCompleted", "CommandError");
        EventWrittenEventArgs failedEvent = events.First(e => e.EventName == "CommandSendFailed");
        EventWrittenEventArgs countEvent = events.Last(e => e.EventName == "PendingCommandCount");

        ReadOnlyCollection<object?>? failedPayload = failedEvent.Payload;
        Assert.NotNull(failedPayload);
        Assert.Equal("1", failedPayload[2]);
        Assert.Equal("session.status", failedPayload[3]);
        Assert.Equal(typeof(WebDriverBiDiConnectionException).FullName, failedPayload[4]);
        Assert.NotEmpty((string)failedPayload[5]!);
        Assert.IsType<long>(failedPayload[6]);

        ReadOnlyCollection<object?>? countPayload = countEvent.Payload;
        Assert.NotNull(countPayload);
        Assert.Equal(0, countPayload[2]);

        Assert.DoesNotContain(events, e => e.EventName == "CommandCompleted");
        Assert.DoesNotContain(events, e => e.EventName == "CommandError");

        await transport.DisconnectAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TestTransportEmitsEventReceivedEvent()
    {
        using TestEventListener listener = new();
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        transport.RegisterEventMessage<TestEventArgs>("protocol.event");

        // The transport writes EventReceived before it dispatches the event to observers, so once
        // the observer has run the event is already in the listener: no timed wait is needed.
        TaskCompletionSource observerInvoked = new(TaskCreationOptions.RunContinuationsAsynchronously);
        transport.OnEventReceived.AddObserver(e =>
        {
            observerInvoked.TrySetResult();
            return Task.CompletedTask;
        });

        await transport.ConnectAsync("ws://localhost:9222", TestContext.Current.CancellationToken);
        listener.ClearEvents(); // Clear connection events

        string json = """
                      {
                        "type": "event",
                        "method": "protocol.event",
                        "params": {
                          "paramName": "paramValue"
                        }
                      }
                      """;
        await connection.RaiseDataReceivedEventAsync(json);
        await observerInvoked.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        List<EventWrittenEventArgs> events = listener.GetEventsForEventName("EventReceived");
        EventWrittenEventArgs eventReceived = Assert.Single(events);

        ReadOnlyCollection<object?>? payload0 = eventReceived.Payload;
        Assert.NotNull(payload0);
        Assert.Equal("protocol.event", payload0[2]);

        await transport.DisconnectAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TestTransportEmitsUnknownMessageReceivedEvent()
    {
        using TestEventListener listener = new();
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);

        await transport.ConnectAsync("ws://localhost:9222", TestContext.Current.CancellationToken);
        listener.ClearEvents(); // Clear connection events

        // Simulate unknown message
        string json = """{"type": "unknown", "data": "some data"}""";
        await connection.RaiseDataReceivedEventAsync(json);

        List<EventWrittenEventArgs> events = listener.GetEventsForEventName(TestTimeouts.SafetyBound, "UnknownMessageReceived");
        Assert.Single(events);

        EventWrittenEventArgs unknownEvent = events[0];
        ReadOnlyCollection<object?>? unknownPayload = unknownEvent.Payload;
        Assert.NotNull(unknownPayload);

        Assert.Equal("unknown", unknownPayload[2]);
        Assert.IsType<int>(unknownPayload[3]); // message length

        await transport.DisconnectAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TestTransportEmitsUnknownMessageReceivedEventWithNullType()
    {
        using TestEventListener listener = new();
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);

        await transport.ConnectAsync("ws://localhost:9222", TestContext.Current.CancellationToken);
        listener.ClearEvents(); // Clear connection events

        // Simulate unknown message with null type to test null-coalescing branch
        string json = """{"type": null, "data": "some data"}""";
        await connection.RaiseDataReceivedEventAsync(json);

        List<EventWrittenEventArgs> events = listener.GetEventsForEventName(TestTimeouts.SafetyBound, "UnknownMessageReceived");
        Assert.Single(events);

        EventWrittenEventArgs unknownEvent = events[0];
        ReadOnlyCollection<object?>? unknownPayload = unknownEvent.Payload;
        Assert.NotNull(unknownPayload);

        Assert.Equal("unknown", unknownPayload[2]); // Should fall back to "unknown"
        Assert.IsType<int>(unknownPayload[3]); // message length

        await transport.DisconnectAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TestTransportEmitsProtocolErrorEventForInvalidEventJson()
    {
        using TestEventListener listener = new();
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        transport.RegisterEventMessage<TestEventArgs>("test.event");

        await transport.ConnectAsync("ws://localhost:9222", TestContext.Current.CancellationToken);
        listener.ClearEvents(); // Clear connection events

        // Simulate malformed event (missing required property)
        string json = """
                      {
                        "type": "event",
                        "method": "test.event",
                        "params": {
                          "invalidProperty": "value"
                        }
                      }
                      """;
        await connection.RaiseDataReceivedEventAsync(json);

        List<EventWrittenEventArgs> events = listener.GetEventsForEventName(TestTimeouts.SafetyBound, "ProtocolError");
        Assert.True(events.Count >= 1);

        EventWrittenEventArgs protocolError = events[0];
        ReadOnlyCollection<object?>? protocolPayload = protocolError.Payload;
        Assert.NotNull(protocolPayload);
        Assert.NotEmpty((string)protocolPayload[2]!); // error message
        Assert.NotEmpty((string)protocolPayload[3]!); // message snippet

        await transport.DisconnectAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TestTransportEmitsCommandErrorEventInsteadOfCommandCompletedForInvalidResponseJson()
    {
        using TestEventListener listener = new();
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        await transport.ConnectAsync("ws://localhost:9222", TestContext.Current.CancellationToken);
        Command command = await transport.SendCommandAsync(new TestCommandParameters("session.status"), TestContext.Current.CancellationToken);

        // The "value" field must be a string.
        await connection.RaiseDataReceivedEventAsync($$"""{ "type": "success", "id": {{command.CommandId}}, "result": { "value": {} } }""");
        Assert.True(await command.WaitForCompletionAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken));

        // The event follows the command's completion; disconnecting waits for the reply to be fully processed.
        await transport.DisconnectAsync(TestContext.Current.CancellationToken);
        Assert.IsType<WebDriverBiDiSerializationException>(command.ThrownException);
        EventWrittenEventArgs errorEvent = Assert.Single(listener.GetEventsForEventName("CommandCompleted", "CommandError"));
        Assert.Equal("CommandError", errorEvent.EventName);
        ReadOnlyCollection<object?>? payload = errorEvent.Payload;
        Assert.NotNull(payload);
        Assert.Equal("1", payload[2]);
        Assert.Equal("session.status", payload[3]);
        Assert.Equal("UnsetErrorCode", payload[4]);
        Assert.Equal("invalid response json", payload[5]);
    }

    [Theory]
    [InlineData("""{ "type": "success", "id": 1, "result": { "value": "test" } }""")]
    [InlineData("""{ "type": "success", "id": 1, "result": { "value": {} } }""")]
    [InlineData("""{ "type": "error", "id": 1, "error": "unknown command", "message": "test" }""")]
    [InlineData("""{ "type": "error", "id": 1, "error": "unknown command" }""")]
    public async Task TestTransportEmitsNoOutcomeEventForReplyToCommandWithOutcome(string reply)
    {
        using TestEventListener listener = new();
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        await transport.ConnectAsync("ws://localhost:9222", TestContext.Current.CancellationToken);
        Command command = await transport.SendCommandAsync(new TestCommandParameters("session.status"), TestContext.Current.CancellationToken);

        // A caller gives up by canceling its command and then removing it from the pending commands. Canceling
        // it alone is the moment in between, when the reply is still matched to the command.
        Assert.True(command.Cancel());
        await connection.RaiseDataReceivedEventAsync(reply);
        await transport.DisconnectAsync(TestContext.Current.CancellationToken);

        Assert.True(command.IsCanceled);
        Assert.Empty(listener.GetEventsForEventName("CommandCompleted", "CommandError"));
    }

    [Fact]
    public async Task TestTransportEmitsCommandErrorEventForInvalidErrorJson()
    {
        using TestEventListener listener = new();
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        await transport.ConnectAsync("ws://localhost:9222", TestContext.Current.CancellationToken);
        Command command = await transport.SendCommandAsync(new TestCommandParameters("session.status"), TestContext.Current.CancellationToken);

        // The required "message" field is absent.
        await connection.RaiseDataReceivedEventAsync($$"""{ "type": "error", "id": {{command.CommandId}}, "error": "unknown command" }""");
        Assert.True(await command.WaitForCompletionAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken));

        // The event follows the command's completion; disconnecting waits for the reply to be fully processed.
        await transport.DisconnectAsync(TestContext.Current.CancellationToken);
        EventWrittenEventArgs errorEvent = Assert.Single(listener.GetEventsForEventName("CommandError"));
        ReadOnlyCollection<object?>? payload = errorEvent.Payload;
        Assert.NotNull(payload);
        Assert.Equal("1", payload[2]);
        Assert.Equal("session.status", payload[3]);
        Assert.Equal("invalid error json", payload[5]);
    }

    [Theory]
    [InlineData(100, false)]
    [InlineData(101, true)]
    public async Task TestTransportEmitsProtocolErrorEventForInvalidErrorJson(int messageLength, bool isTruncated)
    {
        using TestEventListener listener = new();
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        await transport.ConnectAsync("ws://localhost:9222", TestContext.Current.CancellationToken);

        // The required "message" field is absent, and the error answers no command.
        string json = """{ "type": "error", "id": null, "error": "unknown command" }""".PadRight(messageLength);
        await connection.RaiseDataReceivedEventAsync(json);

        EventWrittenEventArgs protocolError = Assert.Single(listener.GetEventsForEventName(TestTimeouts.SafetyBound, "ProtocolError"));
        ReadOnlyCollection<object?>? payload = protocolError.Payload;
        Assert.NotNull(payload);
        Assert.Equal(isTruncated ? json[..100] + "..." : json, payload[3]);
    }

    [Fact]
    public async Task TestTransportEmitsProtocolErrorEventWhenMessageProcessingFaults()
    {
        using TestEventListener listener = new();
        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection)
        {
            DeserializeThrowCount = 1,
        };
        await transport.ConnectAsync("ws://localhost:9222", TestContext.Current.CancellationToken);

        await connection.RaiseDataReceivedEventAsync("{}");

        Assert.True(listener.WaitForEvent(e => e.EventName == "ProtocolError" && (string?)e.Payload?[2] == "Simulated deserialization failure" && (string?)e.Payload?[3] == "Unexpected error in message processing loop", TestTimeouts.SafetyBound));
    }

    [Fact]
    public async Task TestTransportEmitsEventHandlerErrorEvent()
    {
        using TestEventListener listener = new();
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection)
        {
            EventHandlerExceptionBehavior = TransportErrorBehavior.Collect,
        };
        transport.RegisterEventMessage<TestEventArgs>("protocol.event");
        transport.OnEventReceived.AddObserver(e =>
        {
            throw new WebDriverBiDiException("Test exception message");
        });

        // The transport writes EventHandlerError before it raises OnEventHandlerErrorOccurred, so
        // once that observer has run the event is already in the listener: no timed wait is needed.
        TaskCompletionSource errorReported = new(TaskCreationOptions.RunContinuationsAsynchronously);
        transport.OnEventHandlerErrorOccurred.AddObserver(e =>
        {
            errorReported.TrySetResult();
            return Task.CompletedTask;
        });

        await transport.ConnectAsync("ws://localhost:9222", TestContext.Current.CancellationToken);
        listener.ClearEvents(); // Clear connection events

        string json = """
                      {
                        "type": "event",
                        "method": "protocol.event",
                        "params": {
                          "paramName": "paramValue"
                        }
                      }
                      """;
        await connection.RaiseDataReceivedEventAsync(json);
        await errorReported.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        List<EventWrittenEventArgs> events = listener.GetEventsForEventName("EventHandlerError");
        EventWrittenEventArgs handlerError = Assert.Single(events);
        ReadOnlyCollection<object?>? handlerPayload = handlerError.Payload;
        Assert.NotNull(handlerPayload);

        Assert.Equal("protocol.event", handlerPayload[2]);
        Assert.Equal("Test exception message", handlerPayload[3]);

        // Collect mode surfaces the collected handler failure when the transport disconnects.
        AggregateException exception = await Assert.ThrowsAsync<AggregateException>(
            async () => await transport.DisconnectAsync(TestContext.Current.CancellationToken));
        Assert.IsType<WebDriverBiDiException>(exception.InnerException);
    }

    [Fact]
    public async Task TestTransportEmitsConnectionErrorEvent()
    {
        using TestEventListener listener = new();
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);

        await transport.ConnectAsync("ws://localhost:9222", TestContext.Current.CancellationToken);
        listener.ClearEvents(); // Clear connection events

        // Simulate connection error
        await connection.RaiseConnectionErrorEventAsync(new InvalidOperationException("Connection lost"));

        List<EventWrittenEventArgs> events = listener.GetEventsForEventName(TestTimeouts.SafetyBound, "ConnectionError");
        Assert.Single(events);

        EventWrittenEventArgs connectionError = events[0];
        ReadOnlyCollection<object?>? connectionPayload = connectionError.Payload;
        Assert.NotNull(connectionPayload);
        Assert.Contains("Connection lost", (string)connectionPayload[2]!);

    }

    [Fact]
    public async Task TestTransportEmitsConnectionErrorEventWhenTakingFastPath()
    {
        using TestEventListener listener = new();
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);

        await connection.StartAsync("ws://localhost:9222", TestContext.Current.CancellationToken);
        listener.ClearEvents();

        // The transport has not connected, so it has no session to end: fast-path guard returns early (no lock acquisition).
        // ConnectionError event must still be emitted for observability.
        await connection.RaiseConnectionErrorEventAsync(new InvalidOperationException("Connection lost before the transport connected"));

        List<EventWrittenEventArgs> events = listener.GetEventsForEventName(TestTimeouts.SafetyBound, "ConnectionError");
        Assert.Single(events);

        ReadOnlyCollection<object?>? errorPayload = events[0].Payload;
        Assert.NotNull(errorPayload);
        Assert.Contains("Connection lost before the transport connected", (string)errorPayload[2]!);

    }

    [Fact]
    public async Task TestTransportEmitsPendingCommandCountEvent()
    {
        using TestEventListener listener = new();
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);

        await transport.ConnectAsync("ws://localhost:9222", TestContext.Current.CancellationToken);
        listener.ClearEvents(); // Clear connection events

        TestCommandParameters commandParameters = new("session.status");
        _ = await transport.SendCommandAsync(commandParameters, TestContext.Current.CancellationToken);

        List<EventWrittenEventArgs> events = listener.GetEventsForEventName("PendingCommandCount");
        Assert.True(events.Count >= 1);

        EventWrittenEventArgs countEvent = events[0];
        ReadOnlyCollection<object?>? countPayload = countEvent.Payload;
        Assert.NotNull(countPayload);
        Assert.IsType<int>(countPayload[2]);

        await transport.DisconnectAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TestTransportEmitsCanceledCommandResponseDiscardedEvent()
    {
        using TestEventListener listener = new();
        TaskCompletionSource discardedTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        // This test asserts on Debug or Trace messages, which the default minimum level excludes.
        transport.LogLevel = WebDriverBiDiLogLevel.Trace;
        transport.OnLogMessage.AddObserver(e =>
        {
            if (e.Message.Contains("Discarding late response"))
            {
                discardedTaskCompletionSource.TrySetResult();
            }
        });

        await transport.ConnectAsync("ws://localhost:9222", TestContext.Current.CancellationToken);
        Command command = await transport.SendCommandAsync(new TestCommandParameters("module.command"), TestContext.Current.CancellationToken);
        Stopwatch timeSinceBeforeCancellation = Stopwatch.StartNew();
        transport.CancelCommand(command, CommandCancellationReason.TimedOut);
        listener.ClearEvents();

        await connection.RaiseDataReceivedEventAsync($$$"""{"type":"success","id":{{{command.CommandId}}},"result":{"parameterName":"parameterValue"}}""");
        await discardedTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        List<EventWrittenEventArgs> events = listener.GetEventsForEventName("CanceledCommandResponseDiscarded");
        EventWrittenEventArgs discardedEvent = Assert.Single(events);
        Assert.Equal(EventLevel.Informational, discardedEvent.Level);
        ReadOnlyCollection<object?>? payload = discardedEvent.Payload;
        Assert.NotNull(payload);
        Assert.Equal(command.CommandId.ToString(), payload[2]);
        Assert.Equal("module.command", payload[3]);
        Assert.Equal("TimedOut", payload[4]);

        // Both intervals are read from the same monotonic counter, so the later start can never give the longer one.
        Assert.InRange((long)payload[5]!, 0, timeSinceBeforeCancellation.ElapsedMilliseconds);

        await transport.DisconnectAsync(TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TestMessageStatisticsCountEachKindOfMessageWhenTheSessionEnds(bool isConnectionLost)
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        using TestEventListener listener = new();
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        transport.RegisterEventMessage<TestEventArgs>("protocol.event");
        TaskCompletionSource unknownMessageReceived = new(TaskCreationOptions.RunContinuationsAsynchronously);
        transport.OnUnknownMessageReceived.AddObserver(e => unknownMessageReceived.TrySetResult());
        await transport.ConnectAsync("ws://localhost", cancellationToken);
        Command failingCommand = await transport.SendCommandAsync(new TestCommandParameters("module.command"), cancellationToken);
        Command succeedingCommand = await transport.SendCommandAsync(new TestCommandParameters("module.command"), cancellationToken);
        for (int i = 0; i < 3; i++)
        {
            await connection.RaiseDataReceivedEventAsync("""{ "type": "event", "method": "protocol.event", "params": { "paramName": "paramValue" } }""");
        }

        await connection.RaiseDataReceivedEventAsync($$"""{ "type": "error", "id": {{failingCommand.CommandId}}, "error": "unknown command", "message": "message" }""");
        await connection.RaiseDataReceivedEventAsync($$"""{ "type": "success", "id": {{succeedingCommand.CommandId}}, "result": { "value": "response value" } }""");

        // Messages are processed in order, and each is counted before the next is processed, so once this one,
        // of a kind that is not counted, is reported, all the others have been counted.
        await connection.RaiseDataReceivedEventAsync("""{ "type": "unknown" }""");
        await unknownMessageReceived.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
        if (isConnectionLost)
        {
            await connection.RaiseRemoteDisconnectedEventAsync();
        }

        await transport.DisconnectAsync(cancellationToken);

        EventWrittenEventArgs statisticsEvent = Assert.Single(listener.GetEventsForEventName("MessageStatistics"));
        ReadOnlyCollection<object?>? payload = statisticsEvent.Payload;
        Assert.NotNull(payload);
        Assert.Equal(2L, payload[2]);
        Assert.Equal(1L, payload[3]);
        Assert.Equal(3L, payload[4]);
        Assert.Equal(1L, payload[5]);
    }

    [Fact]
    [Trait("Rule", "C-62")]
    public async Task TestStandaloneConnectionRecordsObserverFailureAsEventHandlerError()
    {
        // A connection used without a transport has no error pipeline, so its default reporter records a failing
        // observer as the EventHandlerError event.
        using TestEventListener listener = new();
        await using TestReportingConnection connection = new();
        connection.OnLogMessage.AddObserver(e => throw new InvalidOperationException("standalone observer failure"));
        listener.ClearEvents();

        await connection.StartAsync("custom://remote", TestContext.Current.CancellationToken);

        // Starting logs two messages, and each failure is recorded.
        List<EventWrittenEventArgs> events = listener.WaitForEventCount("EventHandlerError", 2, TestTimeouts.SafetyBound);
        Assert.Equal(2, events.Count);
        Assert.All(events, handlerError =>
        {
            ReadOnlyCollection<object?>? payload = handlerError.Payload;
            Assert.NotNull(payload);
            Assert.Equal("connection.logMessage", payload[2]);
            Assert.Equal("standalone observer failure", payload[3]);
        });
        await connection.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TestRemoteCloseClosesOutTheSessionEventsOnce()
    {
        // A session the remote end closes still ends with ConnectionClosed and TransportStopped, naming the cause,
        // and the stop that follows raises them no second time.
        using TestEventListener listener = new();
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        await transport.ConnectAsync("ws://localhost:9222", TestContext.Current.CancellationToken);
        listener.ClearEvents();

        await connection.RaiseRemoteDisconnectedEventAsync();
        await transport.DisconnectAsync(TestContext.Current.CancellationToken);

        Assert.Single(listener.GetEventsForEventName("ConnectionClosed"));
        EventWrittenEventArgs stopped = Assert.Single(listener.GetEventsForEventName("TransportStopped"));
        Assert.NotNull(stopped.Payload);
        Assert.Equal("Remote end closed the connection", stopped.Payload[2]);
        Assert.Empty(listener.GetEventsForEventName("ConnectionClosing"));
    }

    [Fact]
    public async Task TestConnectionErrorClosesOutTheSessionEvents()
    {
        using TestEventListener listener = new();
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        await transport.ConnectAsync("ws://localhost:9222", TestContext.Current.CancellationToken);
        listener.ClearEvents();

        await connection.RaiseConnectionErrorEventAsync(new IOException("Simulated read failure"));
        await transport.DisconnectAsync(TestContext.Current.CancellationToken);

        Assert.Single(listener.GetEventsForEventName("ConnectionClosed"));
        EventWrittenEventArgs stopped = Assert.Single(listener.GetEventsForEventName("TransportStopped"));
        Assert.NotNull(stopped.Payload);
        Assert.Equal("Connection error: Simulated read failure", stopped.Payload[2]);
    }

    [Fact]
    public async Task TestDisconnectWhoseStopFailsClosesOutTheSessionEvents()
    {
        // The session is over however the connection's stop went, so its closing events are raised even when that fails.
        using TestEventListener listener = new();
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        await transport.ConnectAsync("ws://localhost:9222", TestContext.Current.CancellationToken);
        listener.ClearEvents();

        // Set after connecting: the double reports itself open while its stop is not bypassed.
        connection.ThrowOnStop = true;
        connection.BypassStop = false;
        await transport.DisconnectAsync(TestContext.Current.CancellationToken);

        Assert.Single(listener.GetEventsForEventName("ConnectionClosing"));
        Assert.Single(listener.GetEventsForEventName("ConnectionClosed"));
        Assert.Single(listener.GetEventsForEventName("TransportStopped"));
    }

    [Fact]
    public async Task TestStopAsTheSessionBeginsIsAnnouncedAfterTheStart()
    {
        using TestEventListener listener = new();
        await using Transport transport = new(new TestWebSocketConnection());
        Task? stopTask = null;
        listener.EventCaptured = e =>
        {
            if (e.EventName == "ConnectionOpened")
            {
                // The ending runs on the thread pool, while the start is held up here.
                stopTask = transport.DisconnectAsync(TestContext.Current.CancellationToken);
                for (int i = 0; i < 10; i++)
                {
                    Task.Run(static () => { }).Wait();
                }
            }
        };

        await transport.ConnectAsync("ws://localhost:9222", TestContext.Current.CancellationToken);
        Assert.NotNull(stopTask);
        await stopTask.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        string[] lifecycleEvents = ["ConnectionOpened", "TransportStarted", "ConnectionClosing", "ConnectionClosed", "TransportStopped"];
        Assert.Equal(lifecycleEvents, listener.GetEventsForEventName(lifecycleEvents).Select(e => e.EventName));
    }

    [Fact]
    public async Task TestFailedConnectRaisesConnectionError()
    {
        // A connect attempt that fails after raising ConnectionOpening raises ConnectionError with the failure,
        // rather than leaving the opening with no outcome.
        using TestEventListener listener = new();
        TestWebSocketConnection connection = new()
        {
            BypassStart = false,
            ConnectWebSocketOverride = (uri, token) => Task.FromException(new WebDriverBiDiConnectionException("Simulated connect failure")),
        };
        await using Transport transport = new(connection);

        await Assert.ThrowsAnyAsync<Exception>(() => transport.ConnectAsync("ws://localhost:9222", TestContext.Current.CancellationToken));

        Assert.Single(listener.GetEventsForEventName("ConnectionOpening"));
        Assert.Empty(listener.GetEventsForEventName("ConnectionOpened"));
        EventWrittenEventArgs error = Assert.Single(listener.GetEventsForEventName("ConnectionError"));
        Assert.NotNull(error.Payload);
        Assert.Contains("Simulated connect failure", (string)error.Payload[2]!);
    }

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
}
