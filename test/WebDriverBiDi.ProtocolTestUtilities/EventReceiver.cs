namespace WebDriverBiDi.TestUtilities;

/// <summary>
/// Receives events raised by a <see cref="TestWebSocketConnection"/>.
/// </summary>
public static class EventReceiver
{
    /// <summary>
    /// Sends an event to the driver, and waits for its observer to receive it.
    /// </summary>
    /// <typeparam name="T">The type of the event arguments.</typeparam>
    /// <param name="connection">The connection that receives the event.</param>
    /// <param name="driver">The driver, which must be started.</param>
    /// <param name="observableEvent">The event that is expected to be raised.</param>
    /// <param name="eventJson">The JSON of the event message.</param>
    /// <param name="cancellationToken">A token that cancels the wait.</param>
    /// <returns>The event arguments.</returns>
    /// <exception cref="InvalidOperationException">Thrown when the driver could not read the event, or did not recognize it. The message gives the reason.</exception>
    /// <remarks>
    /// The driver drops an event it cannot read, so a test that only waits for its observer times out without a reason.
    /// </remarks>
    public static async Task<T> ReceiveEventAsync<T>(this TestWebSocketConnection connection, BiDiDriver driver, ObservableEvent<T> observableEvent, string eventJson, CancellationToken cancellationToken)
        where T : WebDriverBiDiEventArgs
    {
        TaskCompletionSource<T> received = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using EventObserver<T> eventObserver = observableEvent.AddObserver(e => { received.TrySetResult(e); });
        using EventObserver<LogMessageEventArgs> logObserver = driver.OnLogMessage.AddObserver(e =>
        {
            if (e.Level >= WebDriverBiDiLogLevel.Error)
            {
                received.TrySetException(new InvalidOperationException(e.Message));
            }
        });
        using EventObserver<Protocol.UnknownMessageReceivedEventArgs> unknownMessageObserver = driver.OnUnknownMessageReceived.AddObserver(e =>
        {
            received.TrySetException(new InvalidOperationException($"The driver did not recognize the message: {e.Message}"));
        });

        await connection.RaiseDataReceivedEventAsync(eventJson);
        return await received.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
    }
}
