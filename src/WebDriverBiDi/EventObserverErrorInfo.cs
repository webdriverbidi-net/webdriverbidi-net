// <copyright file="EventObserverErrorInfo.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi;

/// <summary>
/// Describes a failure raised by an observable event observer.
/// </summary>
public sealed record EventObserverErrorInfo
{
    /// <summary>
    /// Gets the name of the observable event whose observer faulted.
    /// </summary>
    public required string ObservableEventName { get; init; }

    /// <summary>
    /// Gets the identifier of the observer that faulted.
    /// </summary>
    public required string ObserverId { get; init; }

    /// <summary>
    /// Gets the description of the observer that faulted.
    /// </summary>
    public required string ObserverDescription { get; init; }

    /// <summary>
    /// Gets the exception thrown by the observer.
    /// </summary>
    public required Exception Exception { get; init; }

    /// <summary>
    /// Gets a value indicating whether the handler was registered with
    /// <see cref="ObservableEventHandlerOptions.RunHandlerAsynchronously"/>.
    /// </summary>
    /// <remarks>
    /// The code raising the event does not await such a handler, so its failure always surfaces after the handler
    /// returned, even when the task it returned was already faulted. This is also <see langword="true"/> for the failure
    /// of a subscriber to <see cref="ObservableEventExtensions.ToObservable{T}(ObservableEvent{T})"/>, which is not awaited either.
    /// </remarks>
    public required bool IsAsynchronousHandler { get; init; }
}
