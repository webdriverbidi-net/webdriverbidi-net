// <copyright file="DiagnosticEventQueue.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Internal;

/// <summary>
/// Delivers the diagnostic events of a connection, and of the transport and driver that use it, one at a time and in
/// the order they were raised, so that no operation that raises one waits for its handlers.
/// </summary>
/// <remarks>
/// The queue uses a thread only while it has something to deliver. Its length is not limited.
/// </remarks>
internal sealed class DiagnosticEventQueue
{
    private readonly object queueLock = new();
    private readonly Queue<Func<Task>> deliveries = new();
    private bool isDelivering = false;

    /// <summary>
    /// Adds a delivery to the end of the queue, and returns without waiting for it. The delivery runs in the execution
    /// context of this call, so that handlers see the activity and the logging scopes of the operation that raised the event.
    /// </summary>
    /// <param name="delivery">The function that calls the handlers. It must not throw, nor return a task that fails.</param>
    public void Add(Func<Task> delivery)
    {
        ExecutionContext? context = ExecutionContext.Capture();
        lock (this.queueLock)
        {
            this.deliveries.Enqueue(context is null ? delivery : () => RunInContext(context, delivery));
            if (this.isDelivering)
            {
                return;
            }

            this.isDelivering = true;
        }

        // Unsafe, because each delivery brings its own context.
        ThreadPool.UnsafeQueueUserWorkItem(_ => _ = this.DeliverAsync(), null);
    }

    /// <summary>
    /// Gets a task that completes once everything added before this call has been delivered.
    /// </summary>
    /// <returns>The task, which is already complete if nothing is being delivered.</returns>
    public Task WhenDeliveredAsync()
    {
        TaskCompletionSource<int> deliveredSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (this.queueLock)
        {
            if (!this.isDelivering)
            {
                return Task.CompletedTask;
            }

            this.deliveries.Enqueue(() =>
            {
                deliveredSource.SetResult(0);
                return Task.CompletedTask;
            });
        }

        return deliveredSource.Task;
    }

    private static Task RunInContext(ExecutionContext context, Func<Task> delivery)
    {
        Task deliveryTask = Task.CompletedTask;
        ExecutionContext.Run(context, _ => deliveryTask = delivery(), null);
        return deliveryTask;
    }

    private async Task DeliverAsync()
    {
        while (this.TryTakeDelivery(out Func<Task> delivery))
        {
            await delivery().ConfigureAwait(false);
        }
    }

    private bool TryTakeDelivery(out Func<Task> delivery)
    {
        lock (this.queueLock)
        {
            this.isDelivering = this.deliveries.Count > 0;
            delivery = this.isDelivering ? this.deliveries.Dequeue() : () => Task.CompletedTask;
            return this.isDelivering;
        }
    }
}
