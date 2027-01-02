// <copyright file="CancellationUtilities.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Internal;

/// <summary>
/// A utility class for requesting cancellation of tokens that code outside this library can receive.
/// </summary>
internal static class CancellationUtilities
{
    /// <summary>
    /// Requests cancellation, logging what the callbacks registered on the token throw rather than throwing it, so
    /// that a custom connection or transport cannot interrupt the operation that requests the cancellation.
    /// </summary>
    /// <param name="cancellationTokenSource">The source to cancel. It is canceled before this method returns.</param>
    /// <param name="logAsync">The method that logs a message.</param>
    /// <returns>The task object representing the asynchronous operation.</returns>
    public static async Task CancelAsync(CancellationTokenSource cancellationTokenSource, Func<string, WebDriverBiDiLogLevel, Task> logAsync)
    {
        try
        {
            cancellationTokenSource.Cancel();
        }
        catch (AggregateException ex)
        {
            await LogCallbackFailureAsync(ex, logAsync).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Requests cancellation as <see cref="CancelAsync"/> does, except that the callbacks registered on the token run on the
    /// thread pool, so that one that blocks its thread does not hold up the caller.
    /// </summary>
    /// <param name="cancellationTokenSource">
    /// The source to cancel. It is canceled before this method returns, except on .NET Standard 2.0, where that happens on the thread pool too.
    /// </param>
    /// <param name="logAsync">The method that logs a message.</param>
    /// <returns>A task that completes when the callbacks have ended.</returns>
    public static async Task CancelInBackgroundAsync(CancellationTokenSource cancellationTokenSource, Func<string, WebDriverBiDiLogLevel, Task> logAsync)
    {
        try
        {
#if NETSTANDARD2_0
            await Task.Run(cancellationTokenSource.Cancel).ConfigureAwait(false);
#else
            await cancellationTokenSource.CancelAsync().ConfigureAwait(false);
#endif
        }
        catch (AggregateException ex)
        {
            await LogCallbackFailureAsync(ex, logAsync).ConfigureAwait(false);
        }
    }

    private static Task LogCallbackFailureAsync(AggregateException exception, Func<string, WebDriverBiDiLogLevel, Task> logAsync)
    {
        return logAsync($"Unexpected exception in a cancellation callback: {exception.Message}", WebDriverBiDiLogLevel.Warn);
    }
}
