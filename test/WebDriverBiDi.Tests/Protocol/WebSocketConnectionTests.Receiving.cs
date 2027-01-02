namespace WebDriverBiDi.Protocol;

using System.Net.WebSockets;
using System.Text;
using System.Threading;
using PinchHitter;
using WebDriverBiDi.TestUtilities;

/// <summary>
/// Tests of receiving messages.
/// </summary>
public partial class WebSocketConnectionTests
{
    [Fact]
    [Trait("Rule", "C-17")]
    public async Task TestConnectionCanReceiveData()
    {
        await using Server server = this.CreateServer();
        await server.StartAsync();

        await using WebSocketConnection connection = new();
        await connection.StartAsync($"ws://127.0.0.1:{server.Port}", TestContext.Current.CancellationToken);
        string registeredConnectionId = this.WaitForServerToRegisterConnection();
        connection.OnDataReceived.AddObserver(this.OnConnectionDataReceivedAsync);

        await server.SendWebSocketDataAsync(registeredConnectionId, "Hello back");
        byte[] dataReceivedByConnection = this.WaitForConnectionToReceiveData();

        Assert.Equal("Hello back"u8.ToArray(), dataReceivedByConnection);
        await connection.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    [Trait("Rule", "C-17")]
    public async Task TestConnectionReceivesDataOnBufferBoundary()
    {
        await using Server server = this.CreateServer();
        await server.StartAsync();

        await using WebSocketConnection connection = new();
        await connection.StartAsync($"ws://127.0.0.1:{server.Port}", TestContext.Current.CancellationToken);
        string registeredConnectionId = this.WaitForServerToRegisterConnection();
        connection.OnDataReceived.AddObserver(this.OnConnectionDataReceivedAsync);

        // Create a message on an exact boundary of the buffer
        string data = new('a', 2 * connection.BufferSize);
        await server.SendWebSocketDataAsync(registeredConnectionId, data);
        byte[] dataReceivedByConnection = this.WaitForConnectionToReceiveData();

        Assert.Equal(Encoding.UTF8.GetBytes(data), dataReceivedByConnection);
        await connection.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    [Trait("Rule", "C-17")]
    public async Task TestConnectionReceivesDataOnVeryLongMessage()
    {
        await using Server server = this.CreateServer();
        await server.StartAsync();

        await using WebSocketConnection connection = new();
        await connection.StartAsync($"ws://127.0.0.1:{server.Port}", TestContext.Current.CancellationToken);
        string registeredConnectionId = this.WaitForServerToRegisterConnection();
        connection.OnDataReceived.AddObserver(this.OnConnectionDataReceivedAsync);

        // Create a message on an exact boundary of the buffer
        string data = new('a', 70000);
        await server.SendWebSocketDataAsync(registeredConnectionId, data);
        byte[] dataReceivedByConnection = this.WaitForConnectionToReceiveData();

        Assert.Equal(Encoding.UTF8.GetBytes(data), dataReceivedByConnection);
        await connection.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TestDataReceivedObserverFailureDoesNotEndTheReceiveLoop()
    {
        // A failing observer of OnDataReceived is reported through the connection's observer-error reporter
        // rather than thrown into the receive loop, so the loop goes on delivering later messages, and no
        // connection error is raised.
        int remainingFailures = 1;
        Task OnDataReceivedAsync(ConnectionDataReceivedEventArgs e)
        {
            if (Interlocked.Exchange(ref remainingFailures, 0) == 1)
            {
                throw new InvalidOperationException("observer failure");
            }

            return this.OnConnectionDataReceivedAsync(e);
        }

        await using Server server = this.CreateServer();
        await server.StartAsync();

        int connectionErrorCount = 0;
        await using WebSocketConnection connection = new();
        connection.OnDataReceived.AddObserver(OnDataReceivedAsync);
        connection.OnConnectionError.AddObserver(e =>
        {
            Interlocked.Increment(ref connectionErrorCount);
            return Task.CompletedTask;
        });

        await connection.StartAsync($"ws://127.0.0.1:{server.Port}", TestContext.Current.CancellationToken);
        string registeredConnectionId = this.WaitForServerToRegisterConnection();
        await server.SendWebSocketDataAsync(registeredConnectionId, "first");
        await server.SendWebSocketDataAsync(registeredConnectionId, "second");

        Assert.Equal("second"u8.ToArray(), this.WaitForConnectionToReceiveData());
        Assert.True(connection.IsActive);
        Assert.Equal(0, connectionErrorCount);
        await connection.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TestReceiveLoopEndedByFailureInsideTheLoopLeavesConnectionInactive()
    {
        // A failure inside the receive loop ends it while the socket itself is still open: nothing failed on
        // the wire. A connection that went on reporting itself active afterwards would be adopted by
        // Transport.ConnectAsync, and the session would send on a socket that nothing reads. The connection must
        // report itself inactive by the time the failure is observable, and refuse to be started again.
        await using Server server = this.CreateServer();
        await server.StartAsync();
        TaskCompletionSource clientDisconnected = new(TaskCreationOptions.RunContinuationsAsynchronously);
        server.OnClientDisconnected.AddObserver(_ => clientDisconnected.TrySetResult());

        int remainingFailures = 1;
        bool? isActiveWhenErrorRaised = null;
        TaskCompletionSource errorRaisedTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await using TestWebSocketConnection connection = new()
        {
            BypassStart = false,
            BypassStop = false,
            BypassDataSend = false,
            ReceiveCompletedObserver = result =>
            {
                if (result.MessageType == WebSocketMessageType.Text && Interlocked.Exchange(ref remainingFailures, 0) == 1)
                {
                    throw new InvalidOperationException("receive loop failure");
                }
            },
        };
        connection.OnDataReceived.AddObserver(this.OnConnectionDataReceivedAsync);
        connection.OnConnectionError.AddObserver(e =>
        {
            isActiveWhenErrorRaised = connection.IsActive;
            errorRaisedTaskCompletionSource.TrySetResult();
            return Task.CompletedTask;
        });

        string connectionString = $"ws://127.0.0.1:{server.Port}";
        await connection.StartAsync(connectionString, TestContext.Current.CancellationToken);
        string registeredConnectionId = this.WaitForServerToRegisterConnection();
        await server.SendWebSocketDataAsync(registeredConnectionId, "Hello back");
        await errorRaisedTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        // The value captured inside the error observer is what pins the ordering: the connection is
        // inactive before anyone is told about the failure, not merely by the time StopAsync runs.
        Assert.False(isActiveWhenErrorRaised);
        Assert.False(connection.IsActive);

        // The remote end learns that the connection has gone without waiting for it to be stopped.
        await clientDisconnected.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        await connection.StopAsync(TestContext.Current.CancellationToken);
        WebDriverBiDiConnectionException exception = await Assert.ThrowsAsync<WebDriverBiDiConnectionException>(async () => await connection.StartAsync(connectionString, TestContext.Current.CancellationToken));
        Assert.Contains("has already been closed; a connection serves one session", exception.Message);
    }

    [Fact]
    [Trait("Rule", "C-17")]
    public async Task TestConnectionAssemblesFragmentedMessage()
    {
        await using Server server = this.CreateServer();
        await server.StartAsync();

        TaskCompletionSource taskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new()
        {
            BypassStart = false,
        };

        byte[] part1 = Encoding.UTF8.GetBytes("Hello");
        byte[] part2 = Encoding.UTF8.GetBytes(", World!");
        connection.ReceiveHandler = async (buffer, token, callNum) =>
        {
            if (callNum == 1)
            {
                part1.CopyTo(buffer.Array!, buffer.Offset);
                return await Task.FromResult(new WebSocketReceiveResult(part1.Length, WebSocketMessageType.Text, endOfMessage: false));
            }

            if (callNum == 2)
            {
                part2.CopyTo(buffer.Array!, buffer.Offset);
                return await Task.FromResult(new WebSocketReceiveResult(part2.Length, WebSocketMessageType.Text, endOfMessage: true));
            }

            taskCompletionSource.TrySetResult();
            await Task.Delay(Timeout.Infinite, token);
            throw new OperationCanceledException(token);
        };
        connection.OnDataReceived.AddObserver(this.OnConnectionDataReceivedAsync);

        // Trace also makes the connection log the reassembled message, so this covers the traffic
        // message for the multi-frame path as well as the reassembly itself.
        connection.LogLevel = WebDriverBiDiLogLevel.Trace;
        LogRecorder logs = new(connection.OnLogMessage);
        await connection.StartAsync($"ws://127.0.0.1:{server.Port}", TestContext.Current.CancellationToken);
        this.WaitForServerToRegisterConnection();
        byte[] dataReceivedByConnection = this.WaitForConnectionToReceiveData();
        await connection.StopAsync(TestContext.Current.CancellationToken);


        Assert.Equal("Hello, World!", Encoding.UTF8.GetString(dataReceivedByConnection));
        await logs.WaitForAsync(log => log.Level == WebDriverBiDiLogLevel.Trace && log.Message.Contains("RECV <<< Hello, World!"), TestContext.Current.CancellationToken);
    }

    [Fact]
    [Trait("Rule", "C-17")]
    public async Task TestConnectionAssemblesFragmentedMessageLargerThanInitialBuffer()
    {
        // Three frames, each the size of the receive buffer, force the pooled accumulator to
        // grow twice while assembling the message; every byte must survive both copies and the
        // completed message must be delivered as a single contiguous buffer.
        await using Server server = this.CreateServer();
        await server.StartAsync();

        TaskCompletionSource<byte[]> receivedTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource framesDeliveredTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new()
        {
            BypassStart = false,
        };

        int frameSize = connection.BufferSize;
        byte[][] frames = new byte[3][];
        byte[] expected = new byte[frameSize * frames.Length];
        for (int frameIndex = 0; frameIndex < frames.Length; frameIndex++)
        {
            frames[frameIndex] = new byte[frameSize];
            for (int i = 0; i < frameSize; i++)
            {
                frames[frameIndex][i] = (byte)((frameIndex * 31 + i) % 256);
            }

            frames[frameIndex].CopyTo(expected, frameIndex * frameSize);
        }

        connection.ReceiveHandler = async (buffer, token, callNum) =>
        {
            if (callNum <= frames.Length)
            {
                byte[] frame = frames[callNum - 1];
                frame.CopyTo(buffer.Array!, buffer.Offset);
                return await Task.FromResult(new WebSocketReceiveResult(frame.Length, WebSocketMessageType.Binary, endOfMessage: callNum == frames.Length));
            }

            framesDeliveredTaskCompletionSource.TrySetResult();
            await Task.Delay(Timeout.Infinite, token);
            throw new OperationCanceledException(token);
        };
        connection.OnDataReceived.AddObserver(e => receivedTaskCompletionSource.TrySetResult(e.Data.ToArray()));
        await connection.StartAsync($"ws://127.0.0.1:{server.Port}", TestContext.Current.CancellationToken);
        this.WaitForServerToRegisterConnection();

        byte[] received = await receivedTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        await framesDeliveredTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        await connection.StopAsync(TestContext.Current.CancellationToken);

        Assert.Equal(expected.Length, received.Length);
        Assert.True(received.AsSpan().SequenceEqual(expected), "Reassembled message content did not match the frames that were sent");
    }

    [Fact]
    [Trait("Rule", "C-19")]
    public async Task TestConnectionDeliversNothingForPartialFragmentedMessageOnClose()
    {
        await using Server server = this.CreateServer();
        await server.StartAsync();

        TaskCompletionSource taskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int deliveredMessageCount = 0;
        TestWebSocketConnection connection = new()
        {
            BypassStart = false,
        };
        connection.ReceiveHandler = async (buffer, token, callNum) =>
        {
            if (callNum == 1)
            {
                return await Task.FromResult(new WebSocketReceiveResult(10, WebSocketMessageType.Text, endOfMessage: false));
            }

            if (callNum == 2)
            {
                return await Task.FromResult(new WebSocketReceiveResult(0, WebSocketMessageType.Close, endOfMessage: true));
            }

            await Task.Delay(Timeout.Infinite, token);
            throw new OperationCanceledException(token);
        };

        // The Close frame ends the receive loop, so the loop's own last log line is the point at which
        // the count below is final. Waiting for a third receive call would wait for one the loop has no
        // reason to make.
        connection.LogLevel = WebDriverBiDiLogLevel.Trace;
        connection.OnLogMessage.AddObserver(e =>
        {
            if (e.Message.StartsWith("Ending processing loop", StringComparison.Ordinal))
            {
                taskCompletionSource.TrySetResult();
            }

            return Task.CompletedTask;
        });
        connection.OnDataReceived.AddObserver(e =>
        {
            Interlocked.Increment(ref deliveredMessageCount);
            return this.OnConnectionDataReceivedAsync(e);
        });
        await connection.StartAsync($"ws://127.0.0.1:{server.Port}", TestContext.Current.CancellationToken);
        this.WaitForServerToRegisterConnection();
        await taskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        await connection.StopAsync(TestContext.Current.CancellationToken);

        // The partial fragment was never completed, so no message may have been delivered
        // (the connection discards the partial buffer rather than handing it on).
        Assert.Equal(0, deliveredMessageCount);
    }

    [Fact]
    [Trait("Rule", "C-19")]
    public async Task TestConnectionDeliversNothingForPartialFragmentedMessageOnException()
    {
        await using Server server = this.CreateServer();
        await server.StartAsync();

        TaskCompletionSource taskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int deliveredMessageCount = 0;
        TestWebSocketConnection connection = new()
        {
            BypassStart = false,
        };
        connection.ReceiveHandler = (buffer, token, callNum) =>
        {
            if (callNum == 1)
            {
                return Task.FromResult(new WebSocketReceiveResult(10, WebSocketMessageType.Text, endOfMessage: false));
            }

            taskCompletionSource.TrySetResult();
            throw new OperationCanceledException();
        };
        connection.OnDataReceived.AddObserver(e =>
        {
            Interlocked.Increment(ref deliveredMessageCount);
            return this.OnConnectionDataReceivedAsync(e);
        });
        await connection.StartAsync($"ws://127.0.0.1:{server.Port}", TestContext.Current.CancellationToken);
        this.WaitForServerToRegisterConnection();
        await taskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        await connection.StopAsync(TestContext.Current.CancellationToken);

        // The partial fragment was never completed, so no message may have been delivered
        // (the connection discards the partial buffer rather than handing it on).
        Assert.Equal(0, deliveredMessageCount);
    }

    [Fact]
    [Trait("Rule", "C-20")]
    public async Task TestConnectionDeliversNothingForZeroLengthMessage()
    {
        // A frame carrying no bytes and marked as the end of a message frames a complete message with
        // no content. Nothing may be delivered for it, and it must leave the message that follows
        // untouched: an empty frame never starts an accumulation, so the next frame begins afresh.
        await using Server server = this.CreateServer();
        await server.StartAsync();

        TaskCompletionSource taskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        List<byte[]> deliveredMessages = [];
        TestWebSocketConnection connection = new()
        {
            BypassStart = false,
        };

        byte[] message = Encoding.UTF8.GetBytes("Hello, World!");
        connection.ReceiveHandler = async (buffer, token, callNum) =>
        {
            if (callNum == 1)
            {
                return await Task.FromResult(new WebSocketReceiveResult(0, WebSocketMessageType.Text, endOfMessage: true));
            }

            if (callNum == 2)
            {
                message.CopyTo(buffer.Array!, buffer.Offset);
                return await Task.FromResult(new WebSocketReceiveResult(message.Length, WebSocketMessageType.Text, endOfMessage: true));
            }

            await Task.Delay(Timeout.Infinite, token);
            throw new OperationCanceledException(token);
        };

        // The second frame is the deterministic completion point rather than a wall-clock wait: the
        // receive loop handles frames in order, so a delivery from the second frame proves the
        // zero-length frame ahead of it has already been processed.
        connection.OnDataReceived.AddObserver(e =>
        {
            deliveredMessages.Add(e.Data.ToArray());
            taskCompletionSource.TrySetResult();
            return Task.CompletedTask;
        });
        await connection.StartAsync($"ws://127.0.0.1:{server.Port}", TestContext.Current.CancellationToken);
        this.WaitForServerToRegisterConnection();
        await taskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        await connection.StopAsync(TestContext.Current.CancellationToken);

        // Only the frame with content produces a notification; the zero-length message produces none.
        byte[] delivered = Assert.Single(deliveredMessages);
        Assert.Equal("Hello, World!", Encoding.UTF8.GetString(delivered));
    }

    [Fact]
    public async Task TestConnectionDiscardsReceivedMessageWhenNoDataReceivedObserverIsAttached()
    {
        // With no observer on OnDataReceived there is nobody to take ownership of the message's pooled
        // memory, and notifying would drop the block rather than return it to the pool. The connection
        // must return it itself, and the receive loop must carry on normally afterwards, framing the
        // message that follows exactly as it would otherwise.
        await using Server server = this.CreateServer();
        await server.StartAsync();

        List<ConnectionErrorEventArgs> connectionErrors = [];
        TaskCompletionSource bothMessagesProcessed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new()
        {
            BypassStart = false,
        };

        byte[] firstMessage = Encoding.UTF8.GetBytes("Hello, World!");
        byte[] secondMessage = Encoding.UTF8.GetBytes("Goodbye, World!");
        connection.ReceiveHandler = async (buffer, token, callNum) =>
        {
            if (callNum == 1)
            {
                firstMessage.CopyTo(buffer.Array!, buffer.Offset);
                return await Task.FromResult(new WebSocketReceiveResult(firstMessage.Length, WebSocketMessageType.Text, endOfMessage: true));
            }

            if (callNum == 2)
            {
                secondMessage.CopyTo(buffer.Array!, buffer.Offset);
                return await Task.FromResult(new WebSocketReceiveResult(secondMessage.Length, WebSocketMessageType.Text, endOfMessage: true));
            }

            // A third receive call proves the loop is done with both messages and is asking for more,
            // which is the deterministic point at which the assertions below are final.
            bothMessagesProcessed.TrySetResult();
            await Task.Delay(Timeout.Infinite, token);
            throw new OperationCanceledException(token);
        };

        // No observer is added to OnDataReceived; that absence is the whole point of this test.
        // This test asserts on Trace messages, which the default minimum level excludes.
        connection.LogLevel = WebDriverBiDiLogLevel.Trace;
        LogRecorder logs = new(connection.OnLogMessage);
        connection.OnConnectionError.AddObserver(e =>
        {
            connectionErrors.Add(e);
            return Task.CompletedTask;
        });
        await connection.StartAsync($"ws://127.0.0.1:{server.Port}", TestContext.Current.CancellationToken);
        this.WaitForServerToRegisterConnection();
        await bothMessagesProcessed.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        // The send is the control for the receive assertion below: it proves Trace-level traffic logging
        // is genuinely on, so a missing RECV entry is the discard at work and not a dead log level.
        await connection.SendDataAsync("Anyone there?"u8.ToArray(), TestContext.Current.CancellationToken);
        await connection.StopAsync(TestContext.Current.CancellationToken);


        await logs.WaitForAsync(log => log.Level == WebDriverBiDiLogLevel.Trace && log.Message.StartsWith("SEND >>> ", StringComparison.Ordinal), TestContext.Current.CancellationToken);
        await logs.FlushAsync(connection.RaiseLogMessageEventAsync, TestContext.Current.CancellationToken);
        Assert.DoesNotContain(logs, log => log.Message.StartsWith("RECV <<< ", StringComparison.Ordinal));

        // Disposing a block that was still in use, or disposing one twice, would surface here.
        Assert.Empty(connectionErrors);
    }

    [Fact]
    [Trait("Rule", "C-62")]
    public async Task TestConnectionDeliversMessageWhenTrafficLogObserverThrows()
    {
        // The received message is logged before it is handed on. A log observer that throws is reported
        // through the connection's observer-error reporter rather than thrown, so the message is still
        // delivered, and the receive loop goes on without a connection error.
        await using Server server = this.CreateServer();
        await server.StartAsync();

        TaskCompletionSource messageDelivered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int connectionErrorCount = 0;
        TestWebSocketConnection connection = new()
        {
            BypassStart = false,
        };

        byte[] message = Encoding.UTF8.GetBytes("Hello, World!");
        connection.ReceiveHandler = async (buffer, token, callNum) =>
        {
            if (callNum == 1)
            {
                message.CopyTo(buffer.Array!, buffer.Offset);
                return await Task.FromResult(new WebSocketReceiveResult(message.Length, WebSocketMessageType.Text, endOfMessage: true));
            }

            await Task.Delay(Timeout.Infinite, token);
            throw new OperationCanceledException(token);
        };

        // The traffic message is logged at Trace, which the default minimum level excludes.
        connection.LogLevel = WebDriverBiDiLogLevel.Trace;
        connection.OnLogMessage.AddObserver(e =>
        {
            if (e.Message.StartsWith("RECV <<< ", StringComparison.Ordinal))
            {
                throw new WebDriverBiDiException("Simulated log observer failure");
            }

            return Task.CompletedTask;
        });
        connection.OnDataReceived.AddObserver(e =>
        {
            messageDelivered.TrySetResult();
            return Task.CompletedTask;
        });
        connection.OnConnectionError.AddObserver(e =>
        {
            Interlocked.Increment(ref connectionErrorCount);
            return Task.CompletedTask;
        });
        await connection.StartAsync($"ws://127.0.0.1:{server.Port}", TestContext.Current.CancellationToken);
        this.WaitForServerToRegisterConnection();
        await messageDelivered.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.True(connection.IsActive);
        Assert.Equal(0, connectionErrorCount);
        await connection.StopAsync(TestContext.Current.CancellationToken);
    }
}
