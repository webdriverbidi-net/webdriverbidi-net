namespace WebDriverBiDi.Protocol;

using System.Net.WebSockets;
using System.Text.Json.Serialization.Metadata;
using WebDriverBiDi.TestUtilities;

/// <summary>
/// Tests that a driver, its transport and its connection serve one session, and that a start that never opened the
/// channel does not count as one. The rules are those of docs/specs/transport.md and docs/specs/connection.md.
/// </summary>
public class SingleSessionTests
{
    private const string ConnectionString = "ws://localhost";

    public enum SessionEnd
    {
        Stop,
        CanceledStop,
        FailedStop,
        RemoteDisconnect,
        ConnectionError,
        UnreportedFault,
    }

    public enum ChannelKind
    {
        WebSocket,
        Pipe,
        Custom,
    }

    public static TheoryData<SessionEnd, bool> SessionEnds
    {
        get
        {
            TheoryData<SessionEnd, bool> data = [];
            foreach (SessionEnd end in Enum.GetValues<SessionEnd>())
            {
                data.Add(end, false);
                data.Add(end, true);
            }

            return data;
        }
    }

    public static TheoryData<ChannelKind> ChannelKinds => [.. Enum.GetValues<ChannelKind>()];

    [Theory]
    [MemberData(nameof(SessionEnds))]
    [Trait("Rule", "T-2")]
    [Trait("Rule", "T-7")]
    public async Task TestTransportRefusesAnotherConnectHoweverItsSessionEnded(SessionEnd end, bool isConnectionAdopted)
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TestReportingConnection connection = new();
        await using Transport transport = new(connection);
        if (isConnectionAdopted)
        {
            await connection.StartAsync(ConnectionString, cancellationToken);
        }

        await transport.ConnectAsync(ConnectionString, cancellationToken);
        await EndSessionAsync(transport, connection, end);

        for (int i = 0; i < 2; i++)
        {
            WebDriverBiDiConnectionException exception = await Assert.ThrowsAsync<WebDriverBiDiConnectionException>(async () => await transport.ConnectAsync(ConnectionString, cancellationToken));
            Assert.Contains("session of this transport has ended", exception.Message);
            Assert.Contains("create a new driver", exception.Message);
        }

        Assert.Equal(TransportState.Disconnected, transport.State);
        Assert.Equal(1, connection.StartConnectionCallCount);
    }

    [Fact]
    [Trait("Rule", "T-7")]
    public async Task TestConnectIsRefusedAtOnceWhileTheSessionIsEnding()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TaskCompletionSource releaseStop = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestReportingConnection connection = new() { FirstStopBarrier = releaseStop.Task };
        await using Transport transport = new(connection);
        await transport.ConnectAsync(ConnectionString, cancellationToken);

        // Runs synchronously up to the connection's stop, where it holds the connection lock.
        Task disconnectTask = transport.DisconnectAsync(cancellationToken);
        Assert.False(disconnectTask.IsCompleted);
        Task connectTask = transport.ConnectAsync(ConnectionString, cancellationToken);
        bool isRefusedAtOnce = connectTask.IsCompleted;
        releaseStop.SetResult();
        await disconnectTask;

        Assert.True(isRefusedAtOnce, "The connect waited for the disconnect instead of being refused.");
        Assert.Contains("create a new driver", (await Assert.ThrowsAsync<WebDriverBiDiConnectionException>(() => connectTask)).Message);
    }

    [Theory]
    [MemberData(nameof(SessionEnds))]
    [Trait("Rule", "T-5")]
    public async Task TestRegistrationIsRefusedFromTheStartOfTheConnectOnwards(SessionEnd end, bool isConnectionAdopted)
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        using TestEventListener listener = new();
        TestReportingConnection connection = new();
        await using RegisteringTransport transport = new(connection);
        if (isConnectionAdopted)
        {
            await connection.StartAsync(ConnectionString, cancellationToken);
        }

        RegisterEachKind(transport, "before", isAllowed: true);

        // Written after the transport has published that it is connecting, and before the connection is opened.
        TransportState? stateWhileConnecting = null;
        Exception? connectingCheckFailure = null;
        listener.EventCaptured = e =>
        {
            if (e.EventName == "ConnectionOpening")
            {
                stateWhileConnecting = transport.State;
                connectingCheckFailure = Record.Exception(() => RegisterEachKind(transport, "connecting", isAllowed: false));
            }
        };
        await transport.ConnectAsync(ConnectionString, cancellationToken);
        Assert.Equal(TransportState.Connecting, stateWhileConnecting);
        Assert.Null(connectingCheckFailure);
        RegisterEachKind(transport, "connected", isAllowed: false);

        await EndSessionAsync(transport, connection, end);
        RegisterEachKind(transport, "ended", isAllowed: false);
    }

    [Theory]
    [MemberData(nameof(ChannelKinds))]
    [Trait("Rule", "T-5")]
    [Trait("Rule", "T-8")]
    [Trait("Rule", "C-1")]
    [Trait("Rule", "C-9")]
    public async Task TestConnectCanBeRetriedOnlyUntilTheChannelHasOpened(ChannelKind kind)
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        using TestPipeServer pipeServer = new();
        StartableConnection startable = CreateStartableConnection(kind, pipeServer);
        Connection connection = startable.Connection;
        await using RegisteringTransport transport = new(connection);

        await Assert.ThrowsAnyAsync<Exception>(async () => await transport.ConnectAsync(ConnectionString, cancellationToken));
        Assert.Equal(TransportState.Disconnected, transport.State);
        Assert.False(connection.IsActive);
        RegisterEachKind(transport, "retry", isAllowed: true);

        startable.AllowStart();
        await transport.ConnectAsync(ConnectionString, cancellationToken);
        Assert.Equal(TransportState.Connected, transport.State);
        WebDriverBiDiConnectionException connectedException = await Assert.ThrowsAsync<WebDriverBiDiConnectionException>(async () => await connection.StartAsync(ConnectionString, cancellationToken));
        Assert.Contains($"already connected to {ConnectionString}", connectedException.Message);

        await transport.DisconnectAsync(cancellationToken);
        Assert.False(connection.IsActive);
        WebDriverBiDiConnectionException closedException = await Assert.ThrowsAsync<WebDriverBiDiConnectionException>(async () => await connection.StartAsync(ConnectionString, cancellationToken));
        Assert.Contains("has already been closed; a connection serves one session", closedException.Message);
    }

    [Theory]
    [MemberData(nameof(ChannelKinds))]
    [Trait("Rule", "T-8")]
    [Trait("Rule", "C-9")]
    public async Task TestConnectCanBeRetriedAfterACanceledAttempt(ChannelKind kind)
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        using TestPipeServer pipeServer = new();
        StartableConnection startable = CreateStartableConnection(kind, pipeServer);
        startable.AllowStart();
        await using Transport transport = new(startable.Connection);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await transport.ConnectAsync(ConnectionString, new CancellationToken(true)));
        Assert.Equal(TransportState.Disconnected, transport.State);

        await transport.ConnectAsync(ConnectionString, cancellationToken);
        Assert.Equal(TransportState.Connected, transport.State);
    }

    [Fact]
    [Trait("Rule", "T-8")]
    [Trait("Rule", "C-5")]
    public async Task TestConnectToAnActiveConnectionCanBeRetriedWithItsOwnConnectionString()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TestReportingConnection connection = new();
        await connection.StartAsync(ConnectionString, cancellationToken);
        await using Transport transport = new(connection);

        await Assert.ThrowsAsync<ArgumentException>(async () => await transport.ConnectAsync("ws://other", cancellationToken));
        Assert.Equal(TransportState.Disconnected, transport.State);
        Assert.True(connection.IsActive);

        await transport.ConnectAsync(ConnectionString, cancellationToken);
        Assert.Equal(TransportState.Connected, transport.State);
        Assert.Equal(1, connection.StartConnectionCallCount);
    }

    [Fact]
    [Trait("Rule", "T-39")]
    public async Task TestCommandIdsAreNeverReused()
    {
        const int SenderCount = 20;
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TestReportingConnection connection = new() { StartBarrier = Task.FromException(new InvalidOperationException("Simulated start failure")) };
        await using Transport transport = new(connection);
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await transport.ConnectAsync(ConnectionString, cancellationToken));
        connection.StartBarrier = null;
        await transport.ConnectAsync(ConnectionString, cancellationToken);

        // A command that is over must not free its identifier, which a late reply would still carry.
        Command canceledCommand = await transport.SendCommandAsync(new TestCommandParameters("module.canceled"), cancellationToken);
        transport.CancelCommand(canceledCommand);
        Command[] commands = await Task.WhenAll(Enumerable.Range(0, SenderCount).Select(_ => Task.Run(() => transport.SendCommandAsync(new TestCommandParameters("module.command"), cancellationToken), cancellationToken)));

        Assert.Equal(SenderCount + 1, commands.Append(canceledCommand).Select(command => command.CommandId).Distinct().Count());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Rule", "T-2")]
    public async Task TestDriverCannotBeCreatedWithAUsedTransport(bool isDisposed)
    {
        await using Transport transport = new(new TestReportingConnection());
        if (isDisposed)
        {
            await transport.DisposeAsync();
        }
        else
        {
            await transport.ConnectAsync(ConnectionString, TestContext.Current.CancellationToken);
            await transport.DisconnectAsync(TestContext.Current.CancellationToken);
        }

        ArgumentException exception = Assert.Throws<ArgumentException>(() => _ = new BiDiDriver(TestTimeouts.SafetyBound, transport));
        Assert.Contains("must never have been connected or disposed", exception.Message);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Rule", "T-5")]
    public async Task TestEventRejectedByAnOverriddenRegistrationCanBeRegisteredAgain(bool isPrefix)
    {
        TestReportingConnection connection = new();
        await using RegisteringTransport transport = new(connection);
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, transport);
        transport.BeforeRegistration = () => throw new InvalidOperationException("Simulated rejection");
        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(Register);
        Assert.Equal("Simulated rejection", exception.Message);

        // Left half registered, the event would be reported as registered already.
        transport.BeforeRegistration = null;
        Register();

        void Register() => RegisterWithDriver(driver, isPrefix);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Rule", "T-5")]
    public async Task TestEventIsRefusedWhenAnOverriddenRegistrationStartsTheTransport(bool isPrefix)
    {
        // The override runs outside the transport's lock, so it can start the transport; the registration is then late.
        TestReportingConnection connection = new();
        await using RegisteringTransport transport = new(connection);
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, transport);
        Task? connectTask = null;
        transport.BeforeRegistration = () => connectTask = transport.ConnectAsync(ConnectionString, TestContext.Current.CancellationToken);

        Assert.Throws<InvalidOperationException>(() => RegisterWithDriver(driver, isPrefix));

        Assert.NotNull(connectTask);
        await connectTask;
        Assert.Equal(TransportState.Connected, transport.State);
    }

    [Fact]
    [Trait("Rule", "C-9")]
    public async Task TestStopOfAFailedStartLeavesARetryAlone()
    {
        // The stop is held before it looks at the connection, while the start it was meant for fails and is retried.
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TaskCompletionSource failStart = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource stopEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource releaseStop = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await using TestReportingConnection connection = new() { StartBarrier = failStart.Task };

        Task failedStartTask = connection.StartAsync(ConnectionString, cancellationToken);

        // The stop reads the kind of the connection for its first log message. Only that read is held.
        connection.ConnectionKindRead = () =>
        {
            if (stopEntered.TrySetResult())
            {
                releaseStop.Task.GetAwaiter().GetResult();
            }
        };
        Task stopTask = Task.Run(() => connection.StopAsync(cancellationToken), cancellationToken);
        await stopEntered.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
        failStart.SetException(new InvalidOperationException("Simulated start failure"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => failedStartTask);
        connection.StartBarrier = null;
        await connection.StartAsync(ConnectionString, cancellationToken);

        releaseStop.SetResult();
        await stopTask.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
        Assert.Equal(0, connection.StopConnectionCallCount);
        Assert.True(connection.IsActive);
        Assert.Equal(ConnectionString, connection.ConnectionString);
    }

    [Fact]
    [Trait("Rule", "C-9")]
    public async Task TestStopOfAFailedStartDoesNotWaitForTheReceiveLoopOfARetry()
    {
        // The stop is held inside the implementation's own stop, while the start it was meant for fails and is retried.
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TaskCompletionSource failStart = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource releaseStop = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await using TestReportingConnection connection = new()
        {
            StartBarrier = failStart.Task,
            FirstStopBarrier = releaseStop.Task,
            ShutdownTimeout = Timeout.InfiniteTimeSpan,
        };

        Task failedStartTask = connection.StartAsync(ConnectionString, cancellationToken);
        Task stopTask = connection.StopAsync(cancellationToken);
        Assert.Equal(1, connection.StopConnectionCallCount);
        failStart.SetException(new InvalidOperationException("Simulated start failure"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => failedStartTask);
        connection.StartBarrier = null;
        await connection.StartAsync(ConnectionString, cancellationToken);

        releaseStop.SetResult();
        await stopTask.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
        Assert.True(connection.IsActive);
        Assert.Equal(ConnectionString, connection.ConnectionString);
    }

    private static async Task EndSessionAsync(Transport transport, TestReportingConnection connection, SessionEnd end)
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        if (end == SessionEnd.Stop)
        {
            await transport.DisconnectAsync(cancellationToken);
            return;
        }

        if (end == SessionEnd.CanceledStop)
        {
            // Canceled once the connection is closing, so the session has begun to end.
            using CancellationTokenSource stopTokenSource = new();
            TaskCompletionSource releaseStop = new(TaskCreationOptions.RunContinuationsAsynchronously);
            connection.FirstStopBarrier = releaseStop.Task;
            Task disconnectTask = transport.DisconnectAsync(stopTokenSource.Token);
            Assert.Equal(1, connection.StopConnectionCallCount);
            stopTokenSource.Cancel();
            releaseStop.SetResult();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => disconnectTask);
            return;
        }

        if (end == SessionEnd.FailedStop)
        {
            connection.FirstStopBarrier = Task.FromException(new InvalidOperationException("Simulated stop failure"));
            await Assert.ThrowsAsync<InvalidOperationException>(async () => await transport.DisconnectAsync(cancellationToken));
            return;
        }

        TaskCompletionSource connectionLost = new(TaskCreationOptions.RunContinuationsAsynchronously);
        transport.OnConnectionLost.AddObserver(_ => connectionLost.TrySetResult());
        switch (end)
        {
            case SessionEnd.RemoteDisconnect:
                connection.EndReceiveLoopWithRemoteDisconnect();
                break;
            case SessionEnd.ConnectionError:
                connection.EndReceiveLoopWithConnectionError(new IOException("Simulated read failure"));
                break;
            default:
                connection.EndReceiveLoopWithUnreportedFault(new InvalidOperationException("Simulated receive failure"));
                break;
        }

        await connectionLost.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
    }

    private static void RegisterEachKind(RegisteringTransport transport, string name, bool isAllowed)
    {
        Action[] registrations =
        [
            () => transport.RegisterEventMessage<TestEventArgs>($"{name}.event"),
            () => transport.RegisterEventMessagePrefix<TestEventArgs>($"{name}Prefix."),
            () => transport.RegisterEventMessageType($"{name}.type", typeof(EventMessage<TestEventArgs>)),
            () => transport.RegisterTypeInfoResolver(new DefaultJsonTypeInfoResolver()),
        ];
        foreach (Action registration in registrations)
        {
            if (isAllowed)
            {
                registration();
            }
            else
            {
                Assert.Contains("after the transport has started connecting", Assert.Throws<InvalidOperationException>(registration).Message);
            }
        }
    }

    private static void RegisterWithDriver(BiDiDriver driver, bool isPrefix)
    {
        if (isPrefix)
        {
            driver.RegisterEventPrefix<TestEventArgs>("module.", _ => Task.CompletedTask);
        }
        else
        {
            driver.RegisterEvent<TestEventArgs>("module.event", _ => Task.CompletedTask);
        }
    }

    private static StartableConnection CreateStartableConnection(ChannelKind kind, TestPipeServer pipeServer)
    {
        if (kind == ChannelKind.Pipe)
        {
            // Without its process, the connection cannot start. The reads are simulated, so a stop must not wait for one.
            TestPipeConnection pipeConnection = new(pipeServer)
            {
                ReceiveBlockSignal = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously),
                ShutdownTimeout = TimeSpan.Zero,
            };
            return new StartableConnection(pipeConnection, () => pipeServer.Start(pipeConnection.ReadPipeHandle, pipeConnection.WritePipeHandle));
        }

        if (kind == ChannelKind.Custom)
        {
            TestReportingConnection customConnection = new() { StartBarrier = Task.FromException(new InvalidOperationException("Simulated start failure")) };
            return new StartableConnection(customConnection, () => customConnection.StartBarrier = null);
        }

        bool isOpen = false;
        TestWebSocketConnection webSocketConnection = new()
        {
            BypassStart = false,
            ConnectWebSocketOverride = (_, _) => Task.FromException(new InvalidOperationException("Simulated connect failure")),
            ReceiveHandler = async (_, cancellationToken, _) =>
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                return new WebSocketReceiveResult(0, WebSocketMessageType.Close, true);
            },
            IsConnectionOpenOverride = () => isOpen,
        };
        return new StartableConnection(
            webSocketConnection,
            () => webSocketConnection.ConnectWebSocketOverride = (_, _) =>
            {
                isOpen = true;
                return Task.CompletedTask;
            });
    }

    /// <summary>
    /// A connection whose starts fail before the channel opens, until they are allowed to succeed.
    /// </summary>
    private sealed class StartableConnection(Connection connection, Action allowStart)
    {
        public Connection Connection { get; } = connection;

        public void AllowStart() => allowStart();
    }

    private sealed class RegisteringTransport(Connection connection) : Transport(connection)
    {
        public Action? BeforeRegistration { get; set; }

        public void RegisterEventMessageType(string eventName, Type type)
        {
            this.AddEventMessageType(eventName, type);
        }

        public override void RegisterEventMessage<T>(string eventName)
        {
            this.BeforeRegistration?.Invoke();
            base.RegisterEventMessage<T>(eventName);
        }

        public override void RegisterEventMessagePrefix<T>(string eventNamePrefix)
        {
            this.BeforeRegistration?.Invoke();
            base.RegisterEventMessagePrefix<T>(eventNamePrefix);
        }
    }
}
