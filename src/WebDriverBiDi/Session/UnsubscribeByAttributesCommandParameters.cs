// <copyright file="UnsubscribeByAttributesCommandParameters.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Session;

using System.Text.Json.Serialization;

/// <summary>
/// Provides parameters for the session.unsubscribe command that cancel subscriptions by the event names they were
/// made for.
/// </summary>
public class UnsubscribeByAttributesCommandParameters : UnsubscribeCommandParameters
{
    /// <summary>
    /// Initializes a new instance of the <see cref="UnsubscribeByAttributesCommandParameters"/> class.
    /// </summary>
    /// <param name="eventName">The event from which to unsubscribe.</param>
    /// <param name="additionalEventNames">The additional events from which to unsubscribe.</param>
    public UnsubscribeByAttributesCommandParameters(string eventName, params string[] additionalEventNames)
        : base()
    {
        this.Events.Add(eventName);
        this.Events.AddRange(additionalEventNames);
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="UnsubscribeByAttributesCommandParameters"/> class.
    /// </summary>
    /// <param name="events">The events from which to unsubscribe.</param>
    public UnsubscribeByAttributesCommandParameters(IEnumerable<string> events)
        : base()
    {
        this.Events.AddRange(events);
    }

    /// <summary>
    /// Gets the list of events to which to unsubscribe.
    /// </summary>
    [JsonPropertyName("events")]
    public List<string> Events { get; } = [];
}
