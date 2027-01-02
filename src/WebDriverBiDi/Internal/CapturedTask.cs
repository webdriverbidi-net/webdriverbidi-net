// <copyright file="CapturedTask.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Internal;

/// <summary>
/// Internal data structure pairing a captured handler task with its capture-time metadata:
/// the event name under which a fault should be attributed when the raced-task drain
/// attaches a reporting continuation, and the reporter it goes to if that is not the event's.
/// </summary>
internal readonly struct CapturedTask
{
    /// <summary>
    /// Initializes a new instance of the <see cref="CapturedTask"/> struct.
    /// </summary>
    /// <param name="task">The task of the handler.</param>
    /// <param name="reportedEventName">The name of the event to report a failure under.</param>
    /// <param name="reporter">The reporter of a failure, or <see langword="null"/> to use that of the event.</param>
    public CapturedTask(Task task, string reportedEventName, Func<EventObserverErrorInfo, Task>? reporter)
    {
        this.Task = task;
        this.ReportedEventName = reportedEventName;
        this.Reporter = reporter;
    }

    /// <summary>
    /// Gets the task of the handler.
    /// </summary>
    public Task Task { get; }

    /// <summary>
    /// Gets the name of the event to report a failure under.
    /// </summary>
    public string ReportedEventName { get; }

    /// <summary>
    /// Gets the reporter of a failure, or <see langword="null"/> to use that of the event.
    /// </summary>
    public Func<EventObserverErrorInfo, Task>? Reporter { get; }
}
