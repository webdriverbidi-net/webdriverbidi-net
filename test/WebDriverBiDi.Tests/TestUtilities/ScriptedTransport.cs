namespace WebDriverBiDi.TestUtilities;

using System.Buffers;
using WebDriverBiDi.Protocol;

/// <summary>
/// A custom <see cref="Transport"/> whose overrides do what a test tells them to, including throwing or never returning.
/// </summary>
public sealed class ScriptedTransport : Transport
{
    private int releaseCount;

    /// <summary>
    /// Initializes a new instance of the <see cref="ScriptedTransport"/> class.
    /// </summary>
    /// <param name="connection">The connection of the transport.</param>
    /// <param name="timeProvider">The clock that measures the timeouts of the transport, or <see langword="null"/> for the system clock.</param>
    public ScriptedTransport(Connection connection, TimeProvider? timeProvider = null)
        : base(connection)
    {
        this.TimeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>
    /// Gets or sets what <see cref="CreateIncomingMessage"/> does first.
    /// </summary>
    public Action? OnCreateMessage { get; set; }

    /// <summary>
    /// Gets or sets what <see cref="ProcessMessageAsync"/> does first.
    /// </summary>
    public Func<IncomingMessage, Task>? OnProcess { get; set; }

    /// <summary>
    /// Gets or sets what <see cref="SerializeCommand"/> does first.
    /// </summary>
    public Action? OnSerialize { get; set; }

    /// <summary>
    /// Gets or sets a function that creates the commands.
    /// </summary>
    public Func<long, CommandParameters, Command>? CommandFactory { get; set; }

    /// <summary>
    /// Gets or sets what <see cref="DisposeAsyncCore"/> does.
    /// </summary>
    public Func<Task>? OnRelease { get; set; }

    /// <summary>
    /// Gets or sets what <see cref="CaptureUnhandledError"/> does after it has captured the error.
    /// </summary>
    public Action? OnCaptured { get; set; }

    /// <summary>
    /// Gets how many times <see cref="DisposeAsyncCore"/> has been called.
    /// </summary>
    public int ReleaseCount => Interlocked.CompareExchange(ref this.releaseCount, 0, 0);

    protected override IncomingMessage CreateIncomingMessage(IMemoryOwner<byte> owner, int length)
    {
        this.OnCreateMessage?.Invoke();
        return base.CreateIncomingMessage(owner, length);
    }

    protected override async Task ProcessMessageAsync(IncomingMessage packet, PendingCommandCollection pendingCommands)
    {
        if (this.OnProcess is not null)
        {
            await this.OnProcess(packet);
        }

        await base.ProcessMessageAsync(packet, pendingCommands);
    }

    protected override byte[] SerializeCommand(Command command)
    {
        this.OnSerialize?.Invoke();
        return base.SerializeCommand(command);
    }

    protected override Command CreateCommand(CommandParameters commandData)
    {
        return this.CommandFactory?.Invoke(this.GetNextCommandId(), commandData) ?? base.CreateCommand(commandData);
    }

    protected override void CaptureUnhandledError(UnhandledErrorKind errorType, Exception ex, string terminalReason)
    {
        base.CaptureUnhandledError(errorType, ex, terminalReason);
        this.OnCaptured?.Invoke();
    }

    protected override async ValueTask DisposeAsyncCore()
    {
        Interlocked.Increment(ref this.releaseCount);
        if (this.OnRelease is not null)
        {
            await this.OnRelease();
        }
    }
}
