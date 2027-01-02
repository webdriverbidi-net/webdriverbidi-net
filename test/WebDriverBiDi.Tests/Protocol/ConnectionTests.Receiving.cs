namespace WebDriverBiDi.Protocol;

using System.Text;
using WebDriverBiDi.TestUtilities;

/// <summary>
/// Tests of delivering received messages, and of who releases their memory.
/// </summary>
public partial class ConnectionTests
{
    [Fact]
    [Trait("Rule", "C-23")]
    public async Task TestDeliveringPooledMemoryPassesOwnershipToTheObserverAndLogsTheMessage()
    {
        await using TestReportingConnection connection = new()
        {
            LogLevel = WebDriverBiDiLogLevel.Trace,
        };
        LogRecorder logMessages = new(connection.OnLogMessage);
        ConnectionDataReceivedEventArgs? delivered = null;
        connection.OnDataReceived.AddObserver(e => delivered = e);

        using TrackingMemoryOwner owner = new(Encoding.UTF8.GetBytes("Hello"));
        await connection.DeliverMessageAsync(owner, owner.Length);

        // The observer received the very memory the connection was handed, so no copy was made, and it now owns it.
        Assert.NotNull(delivered);
        Assert.Same(owner, delivered.BufferOwner);
        Assert.Equal(owner.Length, delivered.DataLength);
        Assert.False(owner.IsDisposed);
        await logMessages.FlushAsync(connection.RaiseLogMessageEventAsync, TestContext.Current.CancellationToken);
        Assert.Equal(["RECV <<< Hello"], logMessages.Messages);
    }

    [Fact]
    [Trait("Rule", "C-23")]
    public async Task TestDeliveringPooledMemoryWithNoObserverReturnsTheMemoryWithoutLogging()
    {
        await using TestReportingConnection connection = new()
        {
            LogLevel = WebDriverBiDiLogLevel.Trace,
        };
        LogRecorder logMessages = new(connection.OnLogMessage);

        TrackingMemoryOwner owner = new(Encoding.UTF8.GetBytes("Hello"));
        await connection.DeliverMessageAsync(owner, owner.Length);

        Assert.True(owner.IsDisposed);
        await logMessages.FlushAsync(connection.RaiseLogMessageEventAsync, TestContext.Current.CancellationToken);
        Assert.Empty(logMessages);
    }

    [Fact]
    public async Task TestDeliveringAMessageSucceedsWhenLoggingTheMessageFails()
    {
        // The message is logged before it is delivered. A log observer that throws is reported rather than
        // thrown, so the message is still delivered.
        await using TestReportingConnection connection = new()
        {
            LogLevel = WebDriverBiDiLogLevel.Trace,
        };
        connection.OnLogMessage.AddObserver(e => throw new InvalidOperationException("Simulated log observer failure"));
        int deliveredCount = 0;
        connection.OnDataReceived.AddObserver(e => Interlocked.Increment(ref deliveredCount));

        TrackingMemoryOwner owner = new(Encoding.UTF8.GetBytes("Hello"));
        await connection.DeliverMessageAsync(owner, owner.Length);

        Assert.Equal(1, deliveredCount);
    }

    [Fact]
    [Trait("Rule", "C-23")]
    public async Task TestDeliveringAMessageReturnsTheMemoryWhenTheObserverLeavesMeanwhile()
    {
        await using TestReportingConnection connection = new();
        int deliveredCount = 0;
        EventObserver<ConnectionDataReceivedEventArgs> dataObserver = connection.OnDataReceived.AddObserver(e => Interlocked.Increment(ref deliveredCount));

        // The memory is read once to check the length, before the connection looks for an observer, and again after it.
        int readCount = 0;
        TrackingMemoryOwner owner = new(Encoding.UTF8.GetBytes("Hello"));
        owner.MemoryRead = () =>
        {
            readCount++;
            if (readCount == 2)
            {
                dataObserver.Unobserve();
            }
        };
        await connection.DeliverMessageAsync(owner, owner.Length);

        Assert.Equal(2, readCount);
        Assert.Equal(0, deliveredCount);
        Assert.True(owner.IsDisposed);
    }

    [Fact]
    public async Task TestDeliveringNullPooledMemoryThrows()
    {
        await using TestReportingConnection connection = new();

        ArgumentNullException exception = await Assert.ThrowsAsync<ArgumentNullException>(async () => await connection.DeliverMessageAsync(null!, 0));
        Assert.Equal("messageOwner", exception.ParamName);
    }

    [Fact]
    public async Task TestDeliveringNullMessageBufferThrows()
    {
        await using TestReportingConnection connection = new();

        ArgumentNullException exception = await Assert.ThrowsAsync<ArgumentNullException>(async () => await connection.DeliverMessageBufferAsync(null!));
        Assert.Equal("messageBuffer", exception.ParamName);
    }

    [Theory]
    [Trait("Rule", "C-23")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TestDeliveringPooledMemoryWithLengthOutsideTheMemoryThrowsAndReturnsTheMemory(bool isLengthPastTheEnd)
    {
        await using TestReportingConnection connection = new();
        int deliveredCount = 0;
        connection.OnDataReceived.AddObserver(e => Interlocked.Increment(ref deliveredCount));

        TrackingMemoryOwner owner = new(Encoding.UTF8.GetBytes("Hello"));
        int messageLength = isLengthPastTheEnd ? owner.Memory.Length + 1 : -1;
        ArgumentOutOfRangeException exception = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () => await connection.DeliverMessageAsync(owner, messageLength));

        Assert.Equal("messageLength", exception.ParamName);
        Assert.True(owner.IsDisposed);
        Assert.Equal(0, deliveredCount);
    }

    [Theory]
    [Trait("Rule", "C-23")]
    [Trait("Rule", "C-24")]
    [InlineData(SessionEnd.Stop)]
    [InlineData(SessionEnd.Dispose)]
    [InlineData(SessionEnd.Error)]
    [InlineData(SessionEnd.RemoteDisconnect)]
    public async Task TestAMessageAfterTheEndOfTheSessionIsReleasedRatherThanDelivered(SessionEnd end)
    {
        ScriptedConnection connection = new();
        int deliveryCount = 0;
        connection.OnDataReceived.AddObserver(e =>
        {
            deliveryCount++;
            e.BufferOwner.Dispose();
        });
        LogRecorder warnings = new(connection.OnLogMessage, e => e.Level == WebDriverBiDiLogLevel.Warn);
        await connection.StartAsync(Url, TestToken);
        TrackingMemoryOwner delivered = new(Message);
        await connection.DeliverAsync(delivered, delivered.Length);
        await EndSessionAsync(connection, end);

        TrackingMemoryOwner late = new(Message);
        await connection.DeliverAsync(late, late.Length);

        Assert.Equal(1, deliveryCount);
        Assert.True(late.IsDisposed);
        await warnings.FlushAsync(connection.RaiseLogMessageEventAsync, TestToken);
        Assert.Equal("Discarded a message that arrived after the WebSocket connection was closed or lost", Assert.Single(warnings.Messages));
        await connection.DisposeAsync();
    }

    [Theory]
    [Trait("Rule", "C-20")]
    [Trait("Rule", "C-23")]
    [InlineData(0)]
    [InlineData(2)]
    public async Task TestAnEmptyMessageIsReleasedAndSkipped(int memoryLength)
    {
        await using ScriptedConnection connection = new();
        int deliveryCount = 0;
        connection.OnDataReceived.AddObserver(_ =>
        {
            deliveryCount++;
        });
        await connection.StartAsync(Url, TestToken);
        TrackingMemoryOwner owner = new(new byte[memoryLength]);

        await connection.DeliverAsync(owner, 0);

        Assert.True(owner.IsDisposed);
        Assert.Equal(0, deliveryCount);
    }

    [Fact]
    [Trait("Rule", "C-17")]
    [Trait("Rule", "C-20")]
    public async Task TestAMessageReceivedInPiecesIsDeliveredWholeAndAnEmptyOneIsSkipped()
    {
        await using TestReportingConnection connection = new();
        List<string> delivered = [];
        connection.OnDataReceived.AddObserver(e =>
        {
            using (e.BufferOwner)
            {
                delivered.Add(Encoding.UTF8.GetString(e.BufferOwner.Memory.Span[..e.DataLength]));
            }
        });
        using MessageBuffer messageBuffer = new();

        await connection.DeliverMessageBufferAsync(messageBuffer);
        messageBuffer.Append("Hel"u8);
        messageBuffer.Append("lo"u8);
        await connection.DeliverMessageBufferAsync(messageBuffer);

        Assert.Equal(["Hello"], delivered);
        Assert.False(messageBuffer.HasData);
    }
}
