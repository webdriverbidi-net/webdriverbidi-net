// <copyright file="SubscribeCommandParameters.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Session;

using System.Text.Json.Serialization;

/// <summary>
/// Provides parameters for the session.subscribe command.
/// </summary>
public class SubscribeCommandParameters : CommandParameters<SubscribeCommandResult>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SubscribeCommandParameters"/> class.
    /// </summary>
    /// <param name="eventName">The event to which to subscribe.</param>
    /// <param name="additionalEventNames">The additional events to which to subscribe.</param>
    public SubscribeCommandParameters(string eventName, params string[] additionalEventNames)
    {
        this.Events.Add(eventName);
        this.Events.AddRange(additionalEventNames);
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="SubscribeCommandParameters"/> class.
    /// </summary>
    /// <param name="events">The events to which to subscribe.</param>
    public SubscribeCommandParameters(IEnumerable<string> events)
    {
        this.Events.AddRange(events);
    }

    /// <summary>
    /// Gets the method name of the command.
    /// </summary>
    [JsonIgnore]
    public override string MethodName => "session.subscribe";

    /// <summary>
    /// Gets the list of events to which to subscribe.
    /// </summary>
    [JsonPropertyName("events")]
    public List<string> Events { get; } = [];

    /// <summary>
    /// Gets the list of browsing context IDs for which to subscribe to the specified events.
    /// </summary>
    /// <remarks>
    /// A subscription covers a whole top-level browsing context. The ID of a frame subscribes to the events of its
    /// top-level browsing context, those of every other frame in it included.
    /// <para/>
    /// The two scopes are mutually exclusive: a command that names both browsing contexts and user contexts is
    /// rejected by the remote end with an <c>invalid argument</c> error. Scope the command one way or the other.
    /// </remarks>
    [JsonIgnore]
    public List<string> BrowsingContextIds { get; } = [];

    /// <summary>
    /// Gets the list of user context IDs for which to subscribe to the specified events.
    /// </summary>
    /// <remarks>
    /// The two scopes are mutually exclusive: a command that names both browsing contexts and user contexts is
    /// rejected by the remote end with an <c>invalid argument</c> error. Scope the command one way or the other.
    /// </remarks>
    [JsonIgnore]
    public List<string> UserContextIds { get; } = [];

    /// <summary>
    /// Gets the list of browsing context IDs for which to subscribe to the specified events for serialization purposes.
    /// </summary>
    /// <remarks>
    /// The serializable value is null when the corresponding list is empty, so the property is omitted
    /// from the JSON payload entirely; an empty array is never sent. When the list has entries, they are
    /// sent to the remote end.
    /// </remarks>
    [JsonPropertyName("contexts")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonInclude]
    internal List<string>? SerializableBrowsingContextIds
    {
        get
        {
            if (this.BrowsingContextIds.Count == 0)
            {
                return null;
            }

            return this.BrowsingContextIds;
        }
    }

    /// <summary>
    /// Gets the list of user context IDs for which to subscribe to the specified events for serialization purposes.
    /// </summary>
    /// <remarks>
    /// The serializable value is null when the corresponding list is empty, so the property is omitted
    /// from the JSON payload entirely; an empty array is never sent. When the list has entries, they are
    /// sent to the remote end.
    /// </remarks>
    [JsonPropertyName("userContexts")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonInclude]
    internal List<string>? SerializableUserContextIds
    {
        get
        {
            if (this.UserContextIds.Count == 0)
            {
                return null;
            }

            return this.UserContextIds;
        }
    }
}
