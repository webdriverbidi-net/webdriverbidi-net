namespace WebDriverBiDi.Protocol;

using System.Buffers;
using System.Text;
using PinchHitter;
using WebDriverBiDi.TestUtilities;

public partial class TransportTests
{
    private const string Url = "ws://localhost";
    private const string EventJson = """{ "type": "event", "method": "protocol.event", "params": { "paramName": "paramValue" } }""";
    private const string UnknownJson = """{ "type": "unknown" }""";

    // A deadlock detector, not a timing assumption: a correct implementation completes effectively immediately.
    private static readonly TimeSpan DeadlockDetectionTimeout = TestTimeouts.SafetyBound;

    private static readonly byte[] Message = "{}"u8.ToArray();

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

    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TestTransportCanUseDefaultConnection()
    {
        TaskCompletionSource taskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        static void dataReceivedHandler(ServerDataReceivedEventArgs e) { }
        void connectionHandler(ClientConnectionEventArgs e) { taskCompletionSource.TrySetResult(); }
        await using Server server = new();
        ServerEventObserver<ServerDataReceivedEventArgs> dataReceivedObserver = server.OnDataReceived.AddObserver(dataReceivedHandler);
        ServerEventObserver<ClientConnectionEventArgs> connectedObserver = server.OnClientConnected.AddObserver(connectionHandler);
        await server.StartAsync();

        await using Transport transport = new();
        await transport.ConnectAsync($"ws://localhost:{server.Port}", TestContext.Current.CancellationToken);
        await taskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        await transport.DisconnectAsync(TestContext.Current.CancellationToken);

        await server.StopAsync();
        dataReceivedObserver.Unobserve();
        connectedObserver.Unobserve();
    }

    [Fact]
    public async Task TestStateReflectsConnectionLifecycle()
    {
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);

        Assert.Equal(TransportState.Disconnected, transport.State);

        await transport.ConnectAsync("ws://localhost:1234", TestContext.Current.CancellationToken);
        Assert.Equal(TransportState.Connected, transport.State);

        await transport.DisconnectAsync(TestContext.Current.CancellationToken);
        Assert.Equal(TransportState.Disconnected, transport.State);
    }

    [Fact]
    public void TestShutdownTimeoutRejectsNegativeValue()
    {
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        Assert.Throws<ArgumentOutOfRangeException>(() => transport.ShutdownTimeout = TimeSpan.FromMilliseconds(-5));
    }

    [Fact]
    public void TestShutdownTimeoutAllowsInfiniteTimeSpan()
    {
        // Shutdown waits use Task.Delay, which treats Timeout.InfiniteTimeSpan as "no timeout", so an
        // infinite value is a valid "wait indefinitely for message processing to drain" setting.
        TestWebSocketConnection connection = new();
        Transport transport = new(connection)
        {
            ShutdownTimeout = Timeout.InfiniteTimeSpan,
        };
        Assert.Equal(Timeout.InfiniteTimeSpan, transport.ShutdownTimeout);
    }

    [Fact]
    public async Task TestTransportSubclassesCanAccessConnection()
    {
        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection);
        Assert.Equal(connection, transport.GetConnection());
    }

    [Fact]
    public async Task TestTransportShutdownTimeoutDefaultValue()
    {
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        Assert.Equal(TimeSpan.FromSeconds(10), transport.ShutdownTimeout);
    }

    [Fact]
    public async Task TestTransportShutdownTimeoutCanBeSet()
    {
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection)
        {
            ShutdownTimeout = TimeSpan.FromSeconds(1)
        };
        Assert.Equal(TimeSpan.FromSeconds(1), transport.ShutdownTimeout);
    }

    [Fact]
    public async Task TestConstructionWithConnectionHavingExistingDataReceivedObserverThrows()
    {
        WebSocketConnection connection = new();
        connection.OnDataReceived.AddObserver(e => { });
        Assert.Throws<ArgumentException>(() => new Transport(connection));
    }

    [Fact]
    public async Task TestConstructionWithNullConnectionThrows()
    {
        WebSocketConnection connection = new();
        connection.OnDataReceived.AddObserver(e => { });
        Assert.Throws<ArgumentNullException>(() => new Transport(null!));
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

    private sealed class StallingStopConnection(TimeProvider? timeProvider = null) : TestWebSocketConnection(timeProvider)
    {
        public TaskCompletionSource StopEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource ReleaseStop { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override async Task StopConnectionAsync(CancellationToken cancellationToken)
        {
            this.StopEntered.TrySetResult();
            await this.ReleaseStop.Task;
        }
    }

    private sealed class ParseObservingTransport(WebSocketConnection connection, TimeProvider timeProvider) : TestTransport(connection, timeProvider)
    {
        public Action? ParseObserver { get; set; }

        protected override IncomingMessage CreateIncomingMessage(IMemoryOwner<byte> owner, int length)
        {
            return new IncomingMessage(owner, length, document =>
            {
                this.ParseObserver?.Invoke();
                return document;
            });
        }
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
