namespace WebDriverBiDi.TestUtilities;

/// <summary>
/// A driver that records the arguments of each command instead of executing it.
/// </summary>
public class TestRecordingDriver : BiDiDriver
{
    public CommandParameters? LastCommandParameters { get; private set; }

    public TimeSpan? LastCommandTimeout { get; private set; }

    public CancellationToken LastCancellationToken { get; private set; }

    public override Task<T> ExecuteCommandAsync<T>(CommandParameters<T> commandParameters, TimeSpan? commandTimeout = null, CancellationToken cancellationToken = default)
    {
        return this.ExecuteCommandAsync<T>((CommandParameters)commandParameters, commandTimeout, cancellationToken);
    }

    public override Task<T> ExecuteCommandAsync<T>(CommandParameters commandParameters, TimeSpan? commandTimeout = null, CancellationToken cancellationToken = default)
    {
        this.LastCommandParameters = commandParameters;
        this.LastCommandTimeout = commandTimeout;
        this.LastCancellationToken = cancellationToken;
        return new TaskCompletionSource<T>().Task;
    }
}
