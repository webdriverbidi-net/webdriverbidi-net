namespace WebDriverBiDi.TestUtilities;

using System.Buffers;
using WebDriverBiDi.Protocol;

/// <summary>
/// A custom <see cref="Connection"/> whose transport-specific methods do what a test tells them to, including what the
/// connection specification forbids. It records how the base class calls them.
/// </summary>
public sealed class ScriptedConnection : Connection
{
    private readonly object callsLock = new();
    private readonly List<string> calls = [];
    private readonly TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int openingOrStoppingCount;
    private int sendingCount;
    private int isOpenFlag;
    private int isOverlappedFlag;

    /// <summary>
    /// Initializes a new instance of the <see cref="ScriptedConnection"/> class.
    /// </summary>
    /// <param name="timeProvider">The clock that measures the timeouts of the connection, or <see langword="null"/> for the system clock.</param>
    public ScriptedConnection(TimeProvider? timeProvider = null)
    {
        this.TimeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>
    /// Gets or sets what <see cref="StartConnectionAsync"/> does before it opens the channel.
    /// </summary>
    public Func<CancellationToken, Task>? OnStart { get; set; }

    /// <summary>
    /// Gets or sets what <see cref="StopConnectionAsync"/> does.
    /// </summary>
    public Func<CancellationToken, Task>? OnStop { get; set; }

    /// <summary>
    /// Gets or sets what <see cref="SendConnectionDataAsync"/> does.
    /// </summary>
    public Func<ReadOnlyMemory<byte>, CancellationToken, Task>? OnSend { get; set; }

    /// <summary>
    /// Gets or sets the receive loop. By default, it ends when <see cref="Connection.ConnectionCancellationToken"/> is canceled.
    /// </summary>
    public Func<CancellationToken, Task>? OnReceive { get; set; }

    /// <summary>
    /// Gets or sets what <see cref="DisposeAsyncCore"/> does.
    /// </summary>
    public Func<Task>? OnRelease { get; set; }

    /// <summary>
    /// Gets or sets what <see cref="IsConnectionOpen"/> returns, instead of whether the channel is open.
    /// </summary>
    public Func<bool>? OpenOverride { get; set; }

    /// <summary>
    /// Gets a task that completes when <see cref="DisposeAsyncCore"/> has been called.
    /// </summary>
    public Task Released => this.released.Task;

    /// <summary>
    /// Gets the names of the transport-specific methods, in the order the base class called them.
    /// </summary>
    public List<string> Calls
    {
        get
        {
            lock (this.callsLock)
            {
                return [.. this.calls];
            }
        }
    }

    /// <summary>
    /// Gets a value indicating whether the base class made two calls at once that the connection specification keeps apart.
    /// </summary>
    public bool IsOverlapped => Interlocked.CompareExchange(ref this.isOverlappedFlag, 0, 0) == 1;

    public bool IsChannelOpen => Interlocked.CompareExchange(ref this.isOpenFlag, 0, 0) == 1;

    public CancellationToken Token => this.ConnectionCancellationToken;

    public override ConnectionKind ConnectionKind => ConnectionKind.WebSocket;

    protected override bool IsConnectionOpen => this.OpenOverride?.Invoke() ?? this.IsChannelOpen;

    public Task DeliverAsync(IMemoryOwner<byte> owner, int length) => this.NotifyDataReceivedObserverAsync(owner, length);

    public Task ReportErrorAsync(Exception exception) => this.NotifyConnectionErrorObserversAsync($"Simulated loss: {exception.Message}", exception);

    public Task ReportRemoteDisconnectAsync() => this.NotifyRemoteDisconnectedObserversAsync();

    public Task RaiseLogMessageEventAsync(string message, WebDriverBiDiLogLevel level) => this.LogAsync(message, level);

    protected override async Task StartConnectionAsync(CancellationToken cancellationToken)
    {
        this.BeginCall(nameof(this.StartConnectionAsync), ref this.openingOrStoppingCount);
        try
        {
            if (this.OnStart is not null)
            {
                await this.OnStart(cancellationToken);
            }

            Interlocked.Exchange(ref this.isOpenFlag, 1);
        }
        finally
        {
            Interlocked.Decrement(ref this.openingOrStoppingCount);
        }
    }

    protected override async Task StopConnectionAsync(CancellationToken cancellationToken)
    {
        this.BeginCall(nameof(this.StopConnectionAsync), ref this.openingOrStoppingCount);
        try
        {
            if (this.OnStop is not null)
            {
                await this.OnStop(cancellationToken);
            }

            Interlocked.Exchange(ref this.isOpenFlag, 0);
        }
        finally
        {
            Interlocked.Decrement(ref this.openingOrStoppingCount);
        }
    }

    protected override async Task SendConnectionDataAsync(ReadOnlyMemory<byte> messageBuffer, CancellationToken cancellationToken = default)
    {
        this.BeginCall(nameof(this.SendConnectionDataAsync), ref this.sendingCount);
        try
        {
            if (this.OnSend is not null)
            {
                await this.OnSend(messageBuffer, cancellationToken);
            }
        }
        finally
        {
            Interlocked.Decrement(ref this.sendingCount);
        }
    }

    protected override async Task ReceiveDataAsync()
    {
        CancellationToken cancellationToken = this.ConnectionCancellationToken;
        if (this.OnReceive is not null)
        {
            await this.OnReceive(cancellationToken);
            return;
        }

        await Task.WhenAny(Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken));
    }

    protected override async ValueTask DisposeAsyncCore()
    {
        int noOverlap = 0;
        this.BeginCall(nameof(this.DisposeAsyncCore), ref noOverlap);
        this.released.TrySetResult();
        if (this.OnRelease is not null)
        {
            await this.OnRelease();
        }
    }

    private void BeginCall(string name, ref int count)
    {
        if (Interlocked.Increment(ref count) > 1)
        {
            Interlocked.Exchange(ref this.isOverlappedFlag, 1);
        }

        lock (this.callsLock)
        {
            this.calls.Add(name);
        }
    }
}
