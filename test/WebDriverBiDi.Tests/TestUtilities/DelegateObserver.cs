namespace WebDriverBiDi.TestUtilities;

/// <summary>
/// An observer that calls the delegates it is given.
/// </summary>
/// <typeparam name="T">The type of the data observed.</typeparam>
public sealed class DelegateObserver<T> : IObserver<T>
{
    private readonly Action<T>? onNext;
    private readonly Action<Exception>? onError;
    private readonly Action? onCompleted;

    public DelegateObserver(
        Action<T>? onNext = null,
        Action<Exception>? onError = null,
        Action? onCompleted = null)
    {
        this.onNext = onNext;
        this.onError = onError;
        this.onCompleted = onCompleted;
    }

    public void OnNext(T value) => this.onNext?.Invoke(value);

    public void OnError(Exception error) => this.onError?.Invoke(error);

    public void OnCompleted() => this.onCompleted?.Invoke();
}
