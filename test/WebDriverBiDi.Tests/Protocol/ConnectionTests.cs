namespace WebDriverBiDi.Protocol;

using WebDriverBiDi.TestUtilities;

/// <summary>
/// Tests of the behavior that every kind of connection inherits. The tests in all parts of this class use connections that
/// script or replace the transport-specific methods, so that they can force the order of the operations they are about.
/// </summary>
public partial class ConnectionTests
{
    private const string ConnectionString = "custom://remote";
    private const string Url = "ws://localhost";
    private static readonly byte[] Message = "{}"u8.ToArray();

    public enum SessionEnd
    {
        Stop,
        Dispose,
        Error,
        RemoteDisconnect,
    }

    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    [Theory]
    [Trait("Rule", "C-3")]
    [Trait("Rule", "C-48")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TestIsActiveNeverThrows(bool isThrowing)
    {
        ScriptedConnection connection = new();
        await connection.StartAsync(Url, TestToken);
        Assert.True(connection.IsActive);

        connection.OpenOverride = () => isThrowing ? throw new InvalidOperationException("Simulated failure") : false;
        Assert.False(connection.IsActive);
        await Assert.ThrowsAsync<WebDriverBiDiConnectionException>(() => connection.SendDataAsync(Message, TestToken));
        await connection.DisposeAsync();
    }

    [Fact]
    [Trait("Rule", "C-3")]
    public async Task TestDiagnosticPropertiesCanBeReadInEveryState()
    {
        Gate start = new();
        Gate stop = new();
        ScriptedConnection connection = new() { OnStart = _ => start.PassAsync(), OnStop = _ => stop.PassAsync() };
        Assert.False(connection.IsActive);
        Assert.Empty(connection.ConnectionString);

        Task startTask = connection.StartAsync(Url, TestToken);
        await start.Reached;
        Assert.False(connection.IsActive);
        Assert.Equal(Url, connection.ConnectionString);
        start.Open();
        await startTask;
        Assert.True(connection.IsActive);

        Task stopTask = connection.StopAsync(TestToken);
        await stop.Reached;
        Assert.False(connection.IsActive);
        Assert.Equal(Url, connection.ConnectionString);
        stop.Open();
        await stopTask;
        Assert.False(connection.IsActive);
        Assert.Empty(connection.ConnectionString);
    }

    [Fact]
    public void TestTimeoutsCanBeSet()
    {
        ScriptedConnection connection = new()
        {
            StartupTimeout = TimeSpan.FromSeconds(1),
            ShutdownTimeout = TimeSpan.FromSeconds(2),
            DataTimeout = TimeSpan.FromSeconds(3),
        };

        Assert.Equal(TimeSpan.FromSeconds(1), connection.StartupTimeout);
        Assert.Equal(TimeSpan.FromSeconds(2), connection.ShutdownTimeout);
        Assert.Equal(TimeSpan.FromSeconds(3), connection.DataTimeout);
    }

    [Fact]
    public void TestStartupTimeoutRejectsNegativeValue()
    {
        WebSocketConnection connection = new();
        Assert.Throws<ArgumentOutOfRangeException>(() => connection.StartupTimeout = TimeSpan.FromMilliseconds(-5));
    }

    [Fact]
    public void TestStartupTimeoutRejectsInfiniteTimeSpan()
    {
        // The startup budget is computed by subtracting elapsed time, so an infinite (negative)
        // value would read as an already-expired budget rather than "wait forever"; it is rejected.
        WebSocketConnection connection = new();
        Assert.Throws<ArgumentOutOfRangeException>(() => connection.StartupTimeout = Timeout.InfiniteTimeSpan);
    }

    [Fact]
    public void TestStartupTimeoutRejectsValueExceedingMaximum()
    {
        WebSocketConnection connection = new();
        Assert.Throws<ArgumentOutOfRangeException>(() => connection.StartupTimeout = TimeSpan.FromDays(60));
    }

    [Fact]
    public void TestShutdownTimeoutRejectsNegativeValue()
    {
        WebSocketConnection connection = new();
        Assert.Throws<ArgumentOutOfRangeException>(() => connection.ShutdownTimeout = TimeSpan.FromMilliseconds(-5));
    }

    [Fact]
    public void TestShutdownTimeoutAllowsInfiniteTimeSpan()
    {
        // Shutdown waits are bounded by Task.Delay/CancellationTokenSource, both of which treat
        // Timeout.InfiniteTimeSpan as "no timeout", so an infinite value is a valid "wait
        // indefinitely for a clean shutdown" setting.
        WebSocketConnection connection = new()
        {
            ShutdownTimeout = Timeout.InfiniteTimeSpan,
        };
        Assert.Equal(Timeout.InfiniteTimeSpan, connection.ShutdownTimeout);
    }

    [Fact]
    public void TestDataTimeoutRejectsNegativeValue()
    {
        WebSocketConnection connection = new();
        Assert.Throws<ArgumentOutOfRangeException>(() => connection.DataTimeout = TimeSpan.FromMilliseconds(-5));
    }

    private static Task WithinBoundAsync(Task task) => task.WaitAsync(TestTimeouts.SafetyBound, TestToken);

    private static Task<T> WithinBoundAsync<T>(Task<T> task) => task.WaitAsync(TestTimeouts.SafetyBound, TestToken);

    private static Task EndSessionAsync(ScriptedConnection connection, SessionEnd end)
    {
        return end switch
        {
            SessionEnd.Stop => connection.StopAsync(TestToken),
            SessionEnd.Dispose => connection.DisposeAsync().AsTask(),
            SessionEnd.Error => connection.ReportErrorAsync(new InvalidOperationException("loss")),
            _ => connection.ReportRemoteDisconnectAsync(),
        };
    }

    private static Task WhenCanceledAsync(CancellationToken cancellationToken)
    {
        TaskCompletionSource canceled = new(TaskCreationOptions.RunContinuationsAsynchronously);
        cancellationToken.Register(() => canceled.TrySetResult());
        return canceled.Task;
    }
}
