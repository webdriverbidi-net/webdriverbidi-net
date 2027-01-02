namespace WebDriverBiDi.TestUtilities;

/// <summary>
/// Holds up code under test at a chosen place, until the test lets it go on.
/// </summary>
public sealed class Gate
{
    private readonly TaskCompletionSource reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource opened = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>
    /// Gets a task that completes when the code under test has reached the gate.
    /// </summary>
    public Task Reached => this.reached.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

    /// <summary>
    /// Lets everything that reaches the gate go on.
    /// </summary>
    public void Open() => this.opened.TrySetResult();

    /// <summary>
    /// Waits at the gate until it is opened or a token is canceled.
    /// </summary>
    /// <param name="cancellationToken">The token.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    public Task PassAsync(CancellationToken cancellationToken)
    {
        this.reached.TrySetResult();
        return this.opened.Task.WaitAsync(cancellationToken);
    }

    /// <summary>
    /// Waits at the gate until it is opened.
    /// </summary>
    /// <param name="isThreadBlocked"><see langword="true"/> to block the calling thread instead of returning a task that has not completed.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    public Task PassAsync(bool isThreadBlocked = false)
    {
        this.reached.TrySetResult();
        if (isThreadBlocked)
        {
            this.opened.Task.GetAwaiter().GetResult();
        }

        return this.opened.Task;
    }
}
