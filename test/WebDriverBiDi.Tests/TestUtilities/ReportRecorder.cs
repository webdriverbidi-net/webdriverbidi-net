namespace WebDriverBiDi.TestUtilities;


internal sealed class ReportRecorder
{
    private readonly TaskCompletionSource<EventObserverErrorInfo> first = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int count;

    public Task<EventObserverErrorInfo> First => this.first.Task;

    public int Count => Interlocked.CompareExchange(ref this.count, 0, 0);

    public Task ReportAsync(EventObserverErrorInfo errorInfo)
    {
        Interlocked.Increment(ref this.count);
        this.first.TrySetResult(errorInfo);
        return Task.CompletedTask;
    }
}
