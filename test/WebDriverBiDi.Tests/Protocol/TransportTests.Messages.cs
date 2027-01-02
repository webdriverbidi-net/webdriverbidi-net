namespace WebDriverBiDi.Protocol;

using System.Text;
using WebDriverBiDi.BrowsingContext;
using WebDriverBiDi.TestUtilities;

/// <summary>
/// Tests of receiving messages, and of the events and protocol errors they cause.
/// </summary>
public partial class TransportTests
{
    private const string ErrorJson = """{ "type": "error", "id": null, "error": "unknown error", "message": "unexpected" }""";

    [Fact]
    public async Task TestTransportEventReceived()
    {
        string receivedName = string.Empty;
        object? receivedData = null;
        TaskCompletionSource taskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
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
        await taskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.Equal("protocol.event", receivedName);
        Assert.IsType<TestEventArgs>(receivedData);

        TestEventArgs? convertedData = receivedData as TestEventArgs;
        Assert.NotNull(convertedData);
        Assert.Equal("paramValue", convertedData.ParamName);
    }

    [Fact]
    public async Task TestTransportErrorEventReceived()
    {
        object? receivedData = null;
        TaskCompletionSource taskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        transport.OnUnexpectedErrorReceived.AddObserver(e =>
        {
            receivedData = e.ErrorData;
            taskCompletionSource.TrySetResult();
            return Task.CompletedTask;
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

        Assert.IsType<ErrorResult>(receivedData);
        ErrorResult? convertedData = receivedData as ErrorResult;
        Assert.NotNull(convertedData);

        Assert.Equal("unknown error", convertedData.ErrorType);
        Assert.Equal(ErrorCode.UnknownError, convertedData.ErrorCode);
        Assert.Equal("This is a test error message", convertedData.ErrorMessage);
    }

    [Fact]
    public async Task TestTransportErrorEventReceivedWithNullValues()
    {
        string? receivedData = null;
        bool errorEventReceived = false;
        TaskCompletionSource taskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        transport.OnUnknownMessageReceived.AddObserver(e =>
        {
            receivedData = e.Message;
            taskCompletionSource.TrySetResult();
            return Task.CompletedTask;
        });
        transport.OnUnexpectedErrorReceived.AddObserver(e =>
        {
            errorEventReceived = true;
            return Task.CompletedTask;
        });
        string json = """
                      {
                        "type": "event",
                        "method": null
                      }
                      """;
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        await connection.RaiseDataReceivedEventAsync(json);
        await taskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        // An event with a null method is not an error response; it is reported verbatim
        // as an unknown message and never reaches the error observers.
        Assert.NotNull(receivedData);
        Assert.Contains("\"method\": null", receivedData);
        Assert.False(errorEventReceived);
        await transport.DisconnectAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TestTransportRaisesUnknownMessageEventWithMissingMessageType()
    {
        string json = """
                      {
                        "id": 1,
                        "result": {
                          "value": "response value"
                        }
                      }
                      """;
        string loggedEvent = string.Empty;
        TaskCompletionSource taskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        transport.OnUnknownMessageReceived.AddObserver(e =>
        {
            loggedEvent = e.Message;
            taskCompletionSource.TrySetResult();
            return Task.CompletedTask;
        });
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        await connection.RaiseDataReceivedEventAsync(json);
        await taskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.Equal(json, loggedEvent);
    }

    [Fact]
    public async Task TestTransportRaisesUnknownMessageEventWithInvalidMessageTypeValue()
    {
        string json = """
                      {
                        "type": "invalid",
                        "id": 1,
                        "result": {
                          "value": "response value"
                        }
                      }
                      """;
        string loggedEvent = string.Empty;
        TaskCompletionSource taskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        transport.OnUnknownMessageReceived.AddObserver(e =>
        {
            loggedEvent = e.Message;
            taskCompletionSource.TrySetResult();
            return Task.CompletedTask;
        });
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        await connection.RaiseDataReceivedEventAsync(json);
        await taskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.Equal(json, loggedEvent);
    }

    [Theory]
    [InlineData("""{"type":"\ud800","id":1,"result":{"value":"response value"}}""")]
    [InlineData("""{"type":"success","\ud800":1}""")]
    [InlineData("""{"id":1,"\ud800":1,"type":"success","result":{"value":"response value"}}""")]
    [InlineData("""{"type":"event","method":"\ud800","params":{}}""")]
    [InlineData("""{"method":"protocol.event","\ud800":1,"type":"event","params":{}}""")]
    public async Task TestTransportReportsMessageWithUndecodableEnvelopeAndKeepsProcessing(string json)
    {
        string loggedEvent = string.Empty;
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        transport.OnUnknownMessageReceived.AddObserver(e => loggedEvent = e.Message);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        Command command = await transport.SendCommandAsync(new TestCommandParameters("module.command"), TestContext.Current.CancellationToken);

        await connection.RaiseDataReceivedEventAsync(json);
        await connection.RaiseDataReceivedEventAsync($$$"""{"type":"success","id":{{{command.CommandId}}},"result":{"value":"response value"}}""");

        // Messages are processed in order, so the unknown message has been reported once the command completes.
        Assert.True(await command.WaitForCompletionAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken));
        Assert.Equal(json, loggedEvent);
        Assert.True(command.TryGetResult(out CommandResult? result));
        Assert.Equal("response value", Assert.IsType<TestCommandResult>(result).Value);
    }

    [Fact]
    public async Task TestTransportRaisesUnknownMessageEventForSuccessMessageWithMissingId()
    {
        string json = """
                      {
                        "type": "success",
                        "result": {
                          "value": "response value"
                        }
                      }
                      """;
        string loggedEvent = string.Empty;
        TaskCompletionSource taskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        transport.OnUnknownMessageReceived.AddObserver(e =>
        {
            loggedEvent = e.Message;
            taskCompletionSource.TrySetResult();
            return Task.CompletedTask;
        });
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        await connection.RaiseDataReceivedEventAsync(json);
        await taskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.Equal(json, loggedEvent);
    }

    [Fact]
    public async Task TestTransportRaisesUnknownMessageEventForSuccessMessageWithInvalidIdDataType()
    {
        string json = """
                      {
                        "type": "success",
                        "id": true,
                        "result": {
                          "value": "response value"
                        }
                      }
                      """;
        string loggedEvent = string.Empty;
        TaskCompletionSource taskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        transport.OnUnknownMessageReceived.AddObserver(e =>
        {
            loggedEvent = e.Message;
            taskCompletionSource.TrySetResult();
            return Task.CompletedTask;
        });
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        await connection.RaiseDataReceivedEventAsync(json);
        await taskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.Equal(json, loggedEvent);
    }

    [Fact]
    public async Task TestTransportRaisesUnknownMessageEventForSuccessMessageWithInvalidIdValue()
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
        string loggedEvent = string.Empty;
        TaskCompletionSource taskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        transport.OnUnknownMessageReceived.AddObserver(e =>
        {
            loggedEvent = e.Message;
            taskCompletionSource.TrySetResult();
            return Task.CompletedTask;
        });
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        await connection.RaiseDataReceivedEventAsync(json);
        await taskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.Equal(json, loggedEvent);
    }

    [Fact]
    public async Task TestTransportReportsProtocolErrorForErrorMessageWithMissingId()
    {
        string json = """
                      {
                        "type": "error",
                        "error": "unknown error",
                        "message": "This is a test error message"
                      }
                      """;
        bool unknownMessageEventRaised = false;
        List<LogMessageEventArgs> logs = [];
        TaskCompletionSource logTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection)
        {
            ProtocolErrorBehavior = TransportErrorBehavior.Collect,
            UnknownMessageBehavior = TransportErrorBehavior.Collect,
        };

        // Add the log observer after the connect to prevent capturing connection diagnostic messages.
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        transport.OnUnknownMessageReceived.AddObserver(e =>
        {
            unknownMessageEventRaised = true;
            return Task.CompletedTask;
        });
        transport.OnLogMessage.AddObserver(e =>
        {
            if (e.Level > WebDriverBiDiLogLevel.Trace)
            {
                logs.Add(e);
                logTaskCompletionSource.TrySetResult();
            }

            return Task.CompletedTask;
        });
        await connection.RaiseDataReceivedEventAsync(json);
        await logTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.Single(logs);
        Assert.Contains("Unexpected error parsing error JSON", logs[0].Message);
        Assert.Equal(WebDriverBiDiLogLevel.Error, logs[0].Level);

        // With both categories set to Collect, exactly one collected exception proves the
        // malformed-but-recognized message was captured once, as a protocol error, and
        // was not additionally reported as an unknown message.
        AggregateException exception = await Assert.ThrowsAnyAsync<AggregateException>(async () => await transport.DisconnectAsync(TestContext.Current.CancellationToken));
        Assert.Single(exception.InnerExceptions);
        Assert.False(unknownMessageEventRaised);
    }

    [Fact]
    public async Task TestTransportReportsProtocolErrorForErrorMessageWithMissingErrorProperty()
    {
        string json = """
                      {
                        "type": "error",
                        "id": null,
                        "message": "This is a test error message"
                      }
                      """;
        bool unknownMessageEventRaised = false;
        List<LogMessageEventArgs> logs = [];
        TaskCompletionSource logTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection)
        {
            ProtocolErrorBehavior = TransportErrorBehavior.Collect,
            UnknownMessageBehavior = TransportErrorBehavior.Collect,
        };

        // Add the log observer after the connect to prevent capturing connection diagnostic messages.
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        transport.OnUnknownMessageReceived.AddObserver(e =>
        {
            unknownMessageEventRaised = true;
            return Task.CompletedTask;
        });
        transport.OnLogMessage.AddObserver(e =>
        {
            if (e.Level > WebDriverBiDiLogLevel.Trace)
            {
                logs.Add(e);
                logTaskCompletionSource.TrySetResult();
            }

            return Task.CompletedTask;
        });
        await connection.RaiseDataReceivedEventAsync(json);
        await logTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.Single(logs);
        Assert.Contains("Unexpected error parsing error JSON", logs[0].Message);
        Assert.Equal(WebDriverBiDiLogLevel.Error, logs[0].Level);

        // With both categories set to Collect, exactly one collected exception proves the
        // malformed-but-recognized message was captured once, as a protocol error, and
        // was not additionally reported as an unknown message.
        AggregateException exception = await Assert.ThrowsAnyAsync<AggregateException>(async () => await transport.DisconnectAsync(TestContext.Current.CancellationToken));
        Assert.Single(exception.InnerExceptions);
        Assert.False(unknownMessageEventRaised);
    }

    [Fact]
    public async Task TestTransportReportsProtocolErrorForErrorMessageWithMissingMessageProperty()
    {
        string json = """
                      {
                        "type": "error",
                        "id": null,
                        "error": "unknown error"
                      }
                      """;
        bool unknownMessageEventRaised = false;
        List<LogMessageEventArgs> logs = [];
        TaskCompletionSource logTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection)
        {
            ProtocolErrorBehavior = TransportErrorBehavior.Collect,
            UnknownMessageBehavior = TransportErrorBehavior.Collect,
        };

        // Add the log observer after the connect to prevent capturing connection diagnostic messages.
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        transport.OnUnknownMessageReceived.AddObserver(e =>
        {
            unknownMessageEventRaised = true;
            return Task.CompletedTask;
        });
        transport.OnLogMessage.AddObserver(e =>
        {
            if (e.Level > WebDriverBiDiLogLevel.Trace)
            {
                logs.Add(e);
                logTaskCompletionSource.TrySetResult();
            }

            return Task.CompletedTask;
        });
        await connection.RaiseDataReceivedEventAsync(json);
        await logTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.Single(logs);
        Assert.Contains("Unexpected error parsing error JSON", logs[0].Message);
        Assert.Equal(WebDriverBiDiLogLevel.Error, logs[0].Level);

        // With both categories set to Collect, exactly one collected exception proves the
        // malformed-but-recognized message was captured once, as a protocol error, and
        // was not additionally reported as an unknown message.
        AggregateException exception = await Assert.ThrowsAnyAsync<AggregateException>(async () => await transport.DisconnectAsync(TestContext.Current.CancellationToken));
        Assert.Single(exception.InnerExceptions);
        Assert.False(unknownMessageEventRaised);
    }

    [Fact]
    public async Task TestTransportRaisesUnknownMessageEventForEventMessageWithMissingMethod()
    {
        string json = """
                      {
                        "type": "event",
                        "params": {
                          "paramName": "paramValue"
                        }
                      }
                      """;
        string loggedEvent = string.Empty;
        TaskCompletionSource taskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        transport.OnUnknownMessageReceived.AddObserver(e =>
        {
            loggedEvent = e.Message;
            taskCompletionSource.TrySetResult();
            return Task.CompletedTask;
        });
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        await connection.RaiseDataReceivedEventAsync(json);
        await taskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.Equal(json, loggedEvent);
    }

    [Fact]
    public async Task TestTransportRaisesUnknownMessageEventForEventMessageWithMissingParams()
    {
        string json = """
                      {
                        "type": "event",
                        "method": "protocol.event"
                      }
                      """;
        string loggedEvent = string.Empty;
        TaskCompletionSource taskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        transport.OnUnknownMessageReceived.AddObserver(e =>
        {
            loggedEvent = e.Message;
            taskCompletionSource.TrySetResult();
            return Task.CompletedTask;
        });
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        await connection.RaiseDataReceivedEventAsync(json);
        await taskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.Equal(json, loggedEvent);
    }

    [Fact]
    public async Task TestTransportRaisesUnknownMessageEventForEventMessageWithUnregisteredEventMethod()
    {
        string json = """
                      {
                        "type": "event",
                        "method": "protocol.event",
                        "params": {
                          "paramName": "paramValue"
                        }
                      }
                      """;
        string loggedEvent = string.Empty;
        TaskCompletionSource taskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        transport.OnUnknownMessageReceived.AddObserver(e =>
        {
            loggedEvent = e.Message;
            taskCompletionSource.TrySetResult();
            return Task.CompletedTask;
        });
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        await connection.RaiseDataReceivedEventAsync(json);
        await taskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.Equal(json, loggedEvent);
    }

    [Fact]
    public async Task TestTransportReportsProtocolErrorForEventMessageWithMismatchingEventParameters()
    {
        string json = """
                      {
                        "type": "event",
                        "method": "protocol.event",
                        "params": {
                          "invalidParamName": "paramValue"
                        }
                      }
                      """;
        bool unknownMessageEventRaised = false;
        List<LogMessageEventArgs> logs = [];
        TaskCompletionSource logTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection)
        {
            ProtocolErrorBehavior = TransportErrorBehavior.Collect,
            UnknownMessageBehavior = TransportErrorBehavior.Collect,
        };
        transport.RegisterEventMessage<TestEventArgs>("protocol.event");

        // Add the log observer after the connect to prevent capturing connection diagnostic messages.
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        transport.OnUnknownMessageReceived.AddObserver(e =>
        {
            unknownMessageEventRaised = true;
            return Task.CompletedTask;
        });
        transport.OnLogMessage.AddObserver(e =>
        {
            if (e.Level > WebDriverBiDiLogLevel.Trace)
            {
                logs.Add(e);
                logTaskCompletionSource.TrySetResult();
            }

            return Task.CompletedTask;
        });
        await connection.RaiseDataReceivedEventAsync(json);
        await logTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.Single(logs);
        Assert.Contains("Unexpected error parsing event JSON", logs[0].Message);
        Assert.Equal(WebDriverBiDiLogLevel.Error, logs[0].Level);

        // With both categories set to Collect, exactly one collected exception proves the
        // malformed payload of a registered event was captured once, as a protocol error,
        // and was not additionally reported as an unknown message.
        AggregateException exception = await Assert.ThrowsAnyAsync<AggregateException>(async () => await transport.DisconnectAsync(TestContext.Current.CancellationToken));
        Assert.Single(exception.InnerExceptions);
        Assert.False(unknownMessageEventRaised);
    }

    [Fact]
    public async Task TestTransportReportsProtocolErrorForEventMessageWithNullParams()
    {
        // A registered event whose 'params' is JSON null must be reported as a protocol
        // error (surfaced as an error-level log and a capture governed by
        // ProtocolErrorBehavior) — not as an unknown message, and not silently handed to
        // the event dispatch pipeline where it would be misattributed to a user event
        // handler.
        string json = """
                      {
                        "type": "event",
                        "method": "protocol.event",
                        "params": null
                      }
                      """;
        bool unknownMessageEventRaised = false;
        List<LogMessageEventArgs> logs = [];
        TaskCompletionSource logTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection)
        {
            ProtocolErrorBehavior = TransportErrorBehavior.Collect,
            UnknownMessageBehavior = TransportErrorBehavior.Collect,
        };
        transport.RegisterEventMessage<TestEventArgs>("protocol.event");

        // Add the log observer after the connect to prevent capturing connection diagnostic messages.
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        transport.OnUnknownMessageReceived.AddObserver(e =>
        {
            unknownMessageEventRaised = true;
            return Task.CompletedTask;
        });
        transport.OnLogMessage.AddObserver(e =>
        {
            if (e.Level > WebDriverBiDiLogLevel.Trace)
            {
                logs.Add(e);
                logTaskCompletionSource.TrySetResult();
            }

            return Task.CompletedTask;
        });
        await connection.RaiseDataReceivedEventAsync(json);
        await logTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.Single(logs);
        Assert.Contains("Unexpected error parsing event JSON", logs[0].Message);
        Assert.Equal(WebDriverBiDiLogLevel.Error, logs[0].Level);

        // With both categories set to Collect, exactly one collected exception proves the
        // malformed payload of a registered event was captured once, as a protocol error,
        // and was not additionally reported as an unknown message.
        AggregateException exception = await Assert.ThrowsAnyAsync<AggregateException>(async () => await transport.DisconnectAsync(TestContext.Current.CancellationToken));
        Assert.Single(exception.InnerExceptions);
        Assert.False(unknownMessageEventRaised);
    }

    [Fact]
    public async Task TestTransportReportsProtocolErrorForEventMessageDeserializingToNonEventMessageType()
    {
        string json = """
                      {
                        "type": "event",
                        "method": "protocol.event",
                        "params": {
                          "paramName": "paramValue"
                        }
                      }
                      """;
        bool unknownMessageEventRaised = false;
        List<LogMessageEventArgs> logs = [];
        TaskCompletionSource logTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection)
        {
            ProtocolErrorBehavior = TransportErrorBehavior.Collect,
            UnknownMessageBehavior = TransportErrorBehavior.Collect,
        };
        transport.RegisterInvalidEventMessageType("protocol.event", typeof(object));

        // Add the log observer after the connect to prevent capturing connection diagnostic messages.
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        transport.OnUnknownMessageReceived.AddObserver(e =>
        {
            unknownMessageEventRaised = true;
            return Task.CompletedTask;
        });
        transport.OnLogMessage.AddObserver(e =>
        {
            if (e.Level > WebDriverBiDiLogLevel.Trace)
            {
                logs.Add(e);
                logTaskCompletionSource.TrySetResult();
            }

            return Task.CompletedTask;
        });
        await connection.RaiseDataReceivedEventAsync(json);
        await logTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.Single(logs);
        Assert.Contains("Deserialization of event message returned null", logs[0].Message);
        Assert.Equal(WebDriverBiDiLogLevel.Error, logs[0].Level);

        // With both categories set to Collect, exactly one collected exception proves the
        // malformed payload of a registered event was captured once, as a protocol error,
        // and was not additionally reported as an unknown message.
        AggregateException exception = await Assert.ThrowsAnyAsync<AggregateException>(async () => await transport.DisconnectAsync(TestContext.Current.CancellationToken));
        Assert.Single(exception.InnerExceptions);
        Assert.False(unknownMessageEventRaised);
    }

    [Fact]
    public async Task TestTransportIncomingQueueDepthReflectsPendingMessages()
    {
        TaskCompletionSource handlerStartedTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource handlerMayCompleteTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);

        // Pre-connect: documented to return 0 rather than throw.
        Assert.Equal(0, transport.IncomingQueueDepth);

        transport.RegisterEventMessage<TestEventArgs>("protocol.event");
        transport.OnEventReceived.AddObserver(e =>
        {
            handlerStartedTaskCompletionSource.TrySetResult();
            return handlerMayCompleteTaskCompletionSource.Task;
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

        // Raise the first message and wait until the reader has pulled it and begun
        // running the handler. At this point the reader is blocked inside the handler
        // and will not consume additional queued messages until the gate is released.
        await connection.RaiseDataReceivedEventAsync(json);
        await handlerStartedTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        // Enqueue two more messages while the reader is stalled. Writer.WriteAsync
        // completes synchronously for an unbounded channel, so these are observable
        // in the queue immediately.
        await connection.RaiseDataReceivedEventAsync(json);
        await connection.RaiseDataReceivedEventAsync(json);

        Assert.Equal(2, transport.IncomingQueueDepth);

        // Release the handler gate so the reader can drain.
        handlerMayCompleteTaskCompletionSource.TrySetResult();

        await transport.DisconnectAsync(TestContext.Current.CancellationToken);

        // DisconnectAsync awaits Reader.Completion before returning, so the queue
        // has drained by this point and IncomingQueueDepth must be 0. This also
        // exercises the documented post-disconnect read-without-throw contract.
        Assert.Equal(0, transport.IncomingQueueDepth);
    }

    [Fact]
    public async Task TestTransportSilentlyDiscardsFilteredMessages()
    {
        bool unknownMessageRaised = false;
        TaskCompletionSource filteredTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource sentinelTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

        TestWebSocketConnection connection = new();
        FilteringTransport transport = new(connection, filteredTaskCompletionSource);
        transport.OnUnknownMessageReceived.AddObserver(e =>
        {
            if (!e.Message.Contains("sentinel"))
            {
                unknownMessageRaised = true;
            }

            sentinelTaskCompletionSource.TrySetResult();
            return Task.CompletedTask;
        });

        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        // This message should be silently discarded by the transformer.
        await connection.RaiseDataReceivedEventAsync("""{"method":"CDP.someEvent","params":{}}""");

        // Wait for the filtered message to be processed by the transport.
        await filteredTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        // Send a sentinel unknown message to confirm the transport is still processing normally.
        await connection.RaiseDataReceivedEventAsync("""{"type":"sentinel"}""");
        await sentinelTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.False(unknownMessageRaised);
    }

    [Fact]
    public async Task TestErrorResponseForUnknownCommandIdIsReportedWithThatId()
    {
        TaskCompletionSource errorTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection)
        {
            UnexpectedErrorBehavior = TransportErrorBehavior.Terminate,
        };
        transport.OnUnexpectedErrorReceived.AddObserver(e => errorTaskCompletionSource.TrySetResult());
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        await connection.RaiseDataReceivedEventAsync("""{"type":"error","id":999,"error":"unknown error","message":"no such command"}""");
        await errorTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        // The transport notifies OnUnexpectedErrorReceived observers before it records the error in
        // its unhandled-error collection, so the observer firing is not sufficient to guarantee
        // the Terminate behavior is armed. Wait for the error to actually be captured.
        bool errorCaptured = await transport.WaitForCollectedEventHandlerExceptionAsync(TestTimeouts.SafetyBound, TransportErrorBehavior.Terminate);
        Assert.True(errorCaptured);

        WebDriverBiDiException exception = await Assert.ThrowsAnyAsync<WebDriverBiDiException>(async () => await transport.SendCommandAsync(new TestCommandParameters("module.command"), TestContext.Current.CancellationToken));
        Assert.Contains("Received error for unknown command ID 999", exception.Message);
        Assert.NotNull(exception.InnerException);
        Assert.Contains("error for unknown command ID 999: no such command", exception.InnerException.Message);
    }

    [Theory]
    [InlineData(EventJson)]
    [InlineData(UnknownJson)]
    [InlineData(ErrorJson)]
    [Trait("Rule", "E-5")]
    public async Task TestAMessageWhoseEventNobodyObservesIsNotReportedAsDiscarded(string json)
    {
        ScriptedConnection connection = new();
        await using ScriptedTransport transport = new(connection);
        transport.RegisterEventMessage<TestEventArgs>("protocol.event");
        LogRecorder logs = new(transport.OnLogMessage);
        await transport.ConnectAsync(Url, TestToken);

        TrackingMemoryOwner owner = await DeliverAsync(connection, json);
        await WithinBoundAsync(transport.DisconnectAsync(TestToken));

        Assert.True(owner.IsDisposed);
        Assert.Contains("Transport disconnected", logs.Messages);
        Assert.DoesNotContain(logs.Messages, message => message.StartsWith("Discarded", StringComparison.Ordinal));
    }

    [Fact]
    public async Task TestReceivingIsNotHeldUpByParsing()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TaskCompletionSource parseEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using ManualResetEventSlim releaseParse = new();
        TestWebSocketConnection connection = new();
        await using ParseObservingTransport transport = new(connection, new TestTimeProvider());
        transport.ParseObserver = () =>
        {
            parseEntered.TrySetResult();
            releaseParse.Wait(TestTimeouts.SafetyBound);
        };
        await transport.ConnectAsync(Url, cancellationToken);
        try
        {
            await connection.RaiseDataReceivedEventAsync(EventJson);
            await parseEntered.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);

            await Task.Run(() => connection.RaiseDataReceivedEventAsync(EventJson), cancellationToken).WaitAsync(TestTimeouts.SafetyBound / 2, cancellationToken);
            Assert.Equal(1, transport.IncomingQueueDepth);
        }
        finally
        {
            releaseParse.Set();
        }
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
    public async Task TestAnEventWhosePayloadHoldsItsOwnAdditionalDataExposesIt()
    {
        ScriptedConnection connection = new();
        await using Transport transport = new(connection);
        transport.RegisterEventMessage<BrowsingContextInfo>("browsingContext.contextCreated");
        TaskCompletionSource<EventReceivedEventArgs> received = new(TaskCreationOptions.RunContinuationsAsynchronously);
        transport.OnEventReceived.AddObserver(e => received.TrySetResult(e));
        await transport.ConnectAsync(Url, TestToken);

        await DeliverAsync(connection, """{ "type": "event", "method": "browsingContext.contextCreated", "params": { "context": "myContext", "clientWindow": "myWindow", "url": "about:blank", "originalOpener": null, "userContext": "default", "children": null, "extra:name": "value" } }""");

        EventReceivedEventArgs eventArgs = await WithinBoundAsync(received.Task);
        Assert.Same(Assert.IsType<BrowsingContextInfo>(eventArgs.EventData).AdditionalData, eventArgs.AdditionalData);
        Assert.Equal("value", Assert.Contains("extra:name", eventArgs.AdditionalData));
    }

    private class FilteringTransport : Transport
    {
        private readonly TaskCompletionSource filteredMessageProcessed;
        private int messageCount;

        public FilteringTransport(TestWebSocketConnection connection, TaskCompletionSource filteredMessageProcessed)
            : base(connection)
        {
            this.filteredMessageProcessed = filteredMessageProcessed;
        }

        protected override IncomingMessage CreateIncomingMessage(System.Buffers.IMemoryOwner<byte> owner, int length)
        {
            // Only the first message is filtered; subsequent messages pass through normally
            // so the sentinel unknown message can still trigger OnUnknownMessageReceived.
            return Interlocked.Increment(ref this.messageCount) == 1
                ? new TestIncomingMessage(owner, length, false, (doc) => null, this.filteredMessageProcessed)
                : new IncomingMessage(owner, length);
        }
    }
}
