namespace WebDriverBiDi.TestUtilities;

using System.Collections;

/// <summary>
/// Records the log messages raised by an event, which are delivered some time after the operation that logs them.
/// </summary>
/// <remarks>
/// A test waits for the messages it expects. To check that a message was not logged, it first waits for one that is
/// logged later, calls <see cref="FlushAsync"/>, or stops the transport or driver, which waits for delivery: messages
/// are delivered in order.
/// Enumerating the recorder gives the messages recorded so far.
/// </remarks>
public sealed class LogRecorder : IEnumerable<LogMessageEventArgs>
{
    private readonly object recordLock = new();
    private readonly List<LogMessageEventArgs> entries = [];
    private readonly Dictionary<string, TaskCompletionSource> markers = [];
    private readonly Func<LogMessageEventArgs, bool> filter;
    private TaskCompletionSource entryAdded = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>
    /// Initializes a new instance of the <see cref="LogRecorder"/> class.
    /// </summary>
    /// <param name="logEvent">The event whose messages are recorded from now on.</param>
    /// <param name="filter">A function that chooses the messages to record, or <see langword="null"/> to record them all.</param>
    public LogRecorder(ObservableEvent<LogMessageEventArgs> logEvent, Func<LogMessageEventArgs, bool>? filter = null)
    {
        this.filter = filter ?? (_ => true);
        logEvent.AddObserver(this.Record, description: "log recorder");
    }

    /// <summary>
    /// Gets the text of the messages recorded so far.
    /// </summary>
    public IReadOnlyList<string> Messages => [.. this.Select(entry => entry.Message)];

    /// <summary>
    /// Waits until a message that satisfies a condition has been recorded.
    /// </summary>
    /// <param name="condition">The condition.</param>
    /// <param name="cancellationToken">A token that cancels the wait.</param>
    /// <returns>The first such message.</returns>
    /// <exception cref="TimeoutException">Thrown when there is none within <see cref="TestTimeouts.SafetyBound"/>. The message lists those recorded.</exception>
    public async Task<LogMessageEventArgs> WaitForAsync(Func<LogMessageEventArgs, bool> condition, CancellationToken cancellationToken)
    {
        await this.WaitUntilAsync(recorded => recorded.Any(condition), cancellationToken).ConfigureAwait(false);
        return this.First(condition);
    }

    /// <summary>
    /// Waits until a message with the given text has been recorded.
    /// </summary>
    /// <param name="message">The whole text of the message.</param>
    /// <param name="cancellationToken">A token that cancels the wait.</param>
    /// <returns>The first such message.</returns>
    public Task<LogMessageEventArgs> WaitForAsync(string message, CancellationToken cancellationToken)
    {
        return this.WaitForAsync(entry => entry.Message == message, cancellationToken);
    }

    /// <summary>
    /// Waits until a message with the given text has been recorded a number of times.
    /// </summary>
    /// <param name="message">The whole text of the message.</param>
    /// <param name="count">The least number of times.</param>
    /// <param name="cancellationToken">A token that cancels the wait.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    public Task WaitForCountAsync(string message, int count, CancellationToken cancellationToken)
    {
        return this.WaitUntilAsync(recorded => recorded.Count(entry => entry.Message == message) >= count, cancellationToken);
    }

    /// <summary>
    /// Waits until everything logged before this call has been recorded, by logging a message of its own, which it
    /// does not record.
    /// </summary>
    /// <param name="logMessage">A function that logs a message through the component under test.</param>
    /// <param name="cancellationToken">A token that cancels the wait.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    public async Task FlushAsync(Func<string, WebDriverBiDiLogLevel, Task> logMessage, CancellationToken cancellationToken)
    {
        string marker = $"flush {Guid.NewGuid()}";
        TaskCompletionSource flushed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (this.recordLock)
        {
            this.markers[marker] = flushed;
        }

        await logMessage(marker, WebDriverBiDiLogLevel.Fatal).ConfigureAwait(false);
        await flushed.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public IEnumerator<LogMessageEventArgs> GetEnumerator()
    {
        lock (this.recordLock)
        {
            return ((IEnumerable<LogMessageEventArgs>)[.. this.entries]).GetEnumerator();
        }
    }

    /// <inheritdoc/>
    IEnumerator IEnumerable.GetEnumerator() => this.GetEnumerator();

    private async Task WaitUntilAsync(Func<List<LogMessageEventArgs>, bool> condition, CancellationToken cancellationToken)
    {
        Task timeout = Task.Delay(TestTimeouts.SafetyBound, cancellationToken);
        while (true)
        {
            Task nextEntry;
            lock (this.recordLock)
            {
                if (condition(this.entries))
                {
                    return;
                }

                nextEntry = this.entryAdded.Task;
            }

            if (await Task.WhenAny(nextEntry, timeout).ConfigureAwait(false) == timeout)
            {
                cancellationToken.ThrowIfCancellationRequested();
                throw new TimeoutException($"The expected log message was not recorded. Recorded: {string.Join(" | ", this.Messages)}");
            }
        }
    }

    private void Record(LogMessageEventArgs entry)
    {
        TaskCompletionSource added;
        lock (this.recordLock)
        {
            if (this.markers.Remove(entry.Message, out TaskCompletionSource? flushed))
            {
                flushed.TrySetResult();
                return;
            }

            if (!this.filter(entry))
            {
                return;
            }

            this.entries.Add(entry);
            added = this.entryAdded;
            this.entryAdded = new(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        added.TrySetResult();
    }
}
