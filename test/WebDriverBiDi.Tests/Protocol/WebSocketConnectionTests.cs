namespace WebDriverBiDi.Protocol;

using System.Net.WebSockets;
using System.Threading;
using PinchHitter;
using WebDriverBiDi.TestUtilities;

public partial class WebSocketConnectionTests : IAsyncDisposable
{
    private ServerEventObserver<ServerDataReceivedEventArgs>? serverDataReceivedObserver;
    private string lastServerReceivedData = string.Empty;
    private readonly AutoResetEvent serverReceiveSyncEvent = new(false);
    private string connectionId = string.Empty;
    private readonly AutoResetEvent connectionSyncEvent = new(false);
    private ReadOnlyMemory<byte> lastConnectionReceivedData = ReadOnlyMemory<byte>.Empty;
    private readonly AutoResetEvent connectionReceiveSyncEvent = new(false);
    private ServerEventObserver<ClientConnectionEventArgs>? clientConnectedObserver;
    private ServerEventObserver<ClientConnectionEventArgs>? clientDisconnectedObserver;

    public WebSocketConnectionTests()
    {
        this.connectionId = string.Empty;
        this.lastServerReceivedData = string.Empty;
        this.lastConnectionReceivedData = ReadOnlyMemory<byte>.Empty;
        this.connectionReceiveSyncEvent.Reset();
        this.serverReceiveSyncEvent.Reset();
        this.connectionSyncEvent.Reset();
    }

    public async ValueTask DisposeAsync()
    {
        this.serverDataReceivedObserver?.Unobserve();
        this.serverDataReceivedObserver = null;

        this.clientConnectedObserver?.Unobserve();
        this.clientConnectedObserver = null;

        this.clientDisconnectedObserver?.Unobserve();
        this.clientDisconnectedObserver = null;
    }

    [Fact]
    public async Task TestConnectionType()
    {
        await using WebSocketConnection connection = new();
        Assert.Equal(ConnectionKind.WebSocket, connection.ConnectionKind);
    }

    [Fact]
    public async Task TestConnectionLogIncludesSendAndRecvDebugMessages()
    {
        await using Server server = this.CreateServer();
        await server.StartAsync();

        await using WebSocketConnection connection = new();
        // This test asserts on Debug or Trace messages, which the default minimum level excludes.
        connection.LogLevel = WebDriverBiDiLogLevel.Trace;
        connection.OnDataReceived.AddObserver(this.OnConnectionDataReceivedAsync);
        LogRecorder allLogs = new(connection.OnLogMessage);
        await connection.StartAsync($"ws://127.0.0.1:{server.Port}", TestContext.Current.CancellationToken);
        string registeredConnectionId = this.WaitForServerToRegisterConnection();
        this.serverDataReceivedObserver = server.OnDataReceived.AddObserver(this.OnSocketDataReceived);

        await connection.SendDataAsync("Hello world"u8.ToArray(), TestContext.Current.CancellationToken);
        this.WaitForServerToReceiveData();
        await server.SendWebSocketDataAsync(registeredConnectionId, "Hello back");
        this.WaitForConnectionToReceiveData();
        await connection.StopAsync(TestContext.Current.CancellationToken);

        await allLogs.WaitForAsync(e => e.Message.StartsWith("SEND >>> ") && e.Level == WebDriverBiDiLogLevel.Trace, TestContext.Current.CancellationToken);
        await allLogs.WaitForAsync(e => e.Message.StartsWith("RECV <<< ") && e.Level == WebDriverBiDiLogLevel.Trace, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TestConnectionLog()
    {
        await using Server server = this.CreateServer();
        await server.StartAsync();

        await using WebSocketConnection connection = new();
        connection.OnDataReceived.AddObserver(this.OnConnectionDataReceivedAsync);
        LogRecorder logValues = new(connection.OnLogMessage, e => e.Level >= WebDriverBiDiLogLevel.Info);
        await connection.StartAsync($"ws://127.0.0.1:{server.Port}", TestContext.Current.CancellationToken);
        string registeredConnectionId = this.WaitForServerToRegisterConnection();
        this.serverDataReceivedObserver = server.OnDataReceived.AddObserver(this.OnSocketDataReceived);
        await connection.SendDataAsync("Hello world"u8.ToArray(), TestContext.Current.CancellationToken);
        this.WaitForServerToReceiveData();

        await server.SendWebSocketDataAsync(registeredConnectionId, "Hello back");
        this.WaitForConnectionToReceiveData();
        await connection.StopAsync(TestContext.Current.CancellationToken);

        await logValues.WaitForAsync("WebSocket connection closed", TestContext.Current.CancellationToken);
        Assert.Equal(6, logValues.Count());
        Assert.All(logValues, args =>
        {
            Assert.Equal(WebDriverBiDiLogLevel.Info, args.Level);
            Assert.NotNull(args.Message);
        });
    }

    [Fact]
    public async Task TestIsActiveProperty()
    {
        await using Server server = this.CreateServer();
        await server.StartAsync();

        await using WebSocketConnection connection = new();
        Assert.False(connection.IsActive);
        connection.OnDataReceived.AddObserver(this.OnConnectionDataReceivedAsync);
        await connection.StartAsync($"ws://127.0.0.1:{server.Port}", TestContext.Current.CancellationToken);
        this.WaitForServerToRegisterConnection();
        Assert.True(connection.IsActive);
        await connection.StopAsync(TestContext.Current.CancellationToken);
        Assert.False(connection.IsActive);
    }

    [Fact]
    public async Task TestUrlProperty()
    {
        await using Server server = this.CreateServer();
        await server.StartAsync();

        string serverWebSocketUrl = $"ws://127.0.0.1:{server.Port}";
        await using WebSocketConnection connection = new();
        Assert.Equal(string.Empty, connection.ConnectionString);
        connection.OnDataReceived.AddObserver(this.OnConnectionDataReceivedAsync);
        await connection.StartAsync(serverWebSocketUrl, TestContext.Current.CancellationToken);
        this.WaitForServerToRegisterConnection();
        Assert.Equal(serverWebSocketUrl, connection.ConnectionString);
        await connection.StopAsync(TestContext.Current.CancellationToken);
        Assert.Equal(string.Empty, connection.ConnectionString);
    }

    [Fact]
    [Trait("Rule", "C-30")]
    [Trait("Rule", "C-33")]
    public async Task TestConnectionRaisesErrorEventOnWebSocketException()
    {
        await using Server server = this.CreateServer();
        await server.StartAsync();

        WebSocketException readFailure = new("Simulated read failure");
        TaskCompletionSource<ConnectionErrorEventArgs> errorTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await using TestWebSocketConnection connection = new()
        {
            BypassStart = false,
            BypassStop = false,
            ReceiveHandler = (buffer, cancellationToken, callCount) => Task.FromException<WebSocketReceiveResult>(readFailure),
        };
        connection.OnConnectionError.AddObserver(e => errorTaskCompletionSource.TrySetResult(e with { }));

        await connection.StartAsync($"ws://127.0.0.1:{server.Port}", TestContext.Current.CancellationToken);

        ConnectionErrorEventArgs errorArgs = await errorTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Assert.Same(readFailure, errorArgs.Exception);
    }

    [Fact]
    public async Task TestAllLogOutputsAreProduced()
    {
        await using Server server = this.CreateServer();
        await server.StartAsync();

        await using WebSocketConnection connection = new();
        LogRecorder connectionLog = new(connection.OnLogMessage);
        connection.OnDataReceived.AddObserver(this.OnConnectionDataReceivedAsync);

        await connection.StartAsync($"ws://127.0.0.1:{server.Port}", TestContext.Current.CancellationToken);
        this.WaitForServerToRegisterConnection();
        await connection.StopAsync(TestContext.Current.CancellationToken);

        await connectionLog.WaitForAsync(entry => entry.Message.StartsWith("Opening WebSocket connection to "), TestContext.Current.CancellationToken);
        await connectionLog.WaitForAsync("WebSocket connection opened", TestContext.Current.CancellationToken);
        await connectionLog.WaitForAsync("Closing WebSocket connection", TestContext.Current.CancellationToken);
        await connectionLog.WaitForAsync(entry => entry.Message.StartsWith("Client state is "), TestContext.Current.CancellationToken);
        await connectionLog.WaitForAsync(entry => entry.Message.StartsWith("Ending processing loop in state "), TestContext.Current.CancellationToken);
    }

    private Server CreateServer()
    {
        Server server = new();
        server.OnClientConnected.AddObserver(this.OnClientConnected);
        return server;
    }

    private void OnSocketDataReceived(ServerDataReceivedEventArgs e)
    {
        this.lastServerReceivedData = e.Data;
        this.serverReceiveSyncEvent.Set();
    }

    // The three waits below assert that the thing waited for actually happened. Returning the
    // last recorded value on a timeout instead would hand the caller state left over from an
    // earlier step, or the initial empty value, so a wait that expired would surface as a value
    // comparison failing for reasons that have nothing to do with the values, rather than as
    // the timeout it is.
    private string WaitForServerToRegisterConnection()
    {
        Assert.True(this.connectionSyncEvent.WaitOne(TestTimeouts.SafetyBound), $"Server did not register a client connection within {TestTimeouts.SafetyBound.TotalSeconds} seconds.");
        return this.connectionId;
    }

    private string WaitForServerToReceiveData()
    {
        Assert.True(this.serverReceiveSyncEvent.WaitOne(TestTimeouts.SafetyBound), $"Server did not receive data within {TestTimeouts.SafetyBound.TotalSeconds} seconds.");
        return this.lastServerReceivedData;
    }

    private void OnClientConnected(ClientConnectionEventArgs e)
    {
        this.connectionId = e.ConnectionId;
        this.connectionSyncEvent.Set();
    }

    private Task OnConnectionDataReceivedAsync(ConnectionDataReceivedEventArgs e)
    {
        this.lastConnectionReceivedData = e.Data;
        this.connectionReceiveSyncEvent.Set();
        return Task.CompletedTask;
    }

    private byte[] WaitForConnectionToReceiveData()
    {
        Assert.True(this.connectionReceiveSyncEvent.WaitOne(TestTimeouts.SafetyBound), $"Connection did not receive data within {TestTimeouts.SafetyBound.TotalSeconds} seconds.");
        return this.lastConnectionReceivedData.ToArray();
    }
}
