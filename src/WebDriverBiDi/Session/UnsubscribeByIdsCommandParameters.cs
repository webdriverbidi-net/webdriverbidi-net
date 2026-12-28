// <copyright file="UnsubscribeByIdsCommandParameters.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Session;

using System.Text.Json.Serialization;

/// <summary>
/// Provides parameters for the session.unsubscribe command that cancel subscriptions by the IDs the matching
/// session.subscribe commands returned.
/// </summary>
public class UnsubscribeByIdsCommandParameters : UnsubscribeCommandParameters
{
    /// <summary>
    /// Initializes a new instance of the <see cref="UnsubscribeByIdsCommandParameters"/> class.
    /// </summary>
    /// <param name="subscriptionId">The ID of the subscription from which to unsubscribe.</param>
    /// <param name="additionalSubscriptionIds">The IDs of additional subscriptions from which to unsubscribe.</param>
    public UnsubscribeByIdsCommandParameters(string subscriptionId, params string[] additionalSubscriptionIds)
        : base()
    {
        this.SubscriptionIds.Add(subscriptionId);
        this.SubscriptionIds.AddRange(additionalSubscriptionIds);
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="UnsubscribeByIdsCommandParameters"/> class.
    /// </summary>
    /// <param name="subscriptionIds">The IDs of the subscriptions from which to unsubscribe.</param>
    public UnsubscribeByIdsCommandParameters(IEnumerable<string> subscriptionIds)
        : base()
    {
        this.SubscriptionIds.AddRange(subscriptionIds);
    }

    /// <summary>
    /// Gets the list of subscription IDs from which to unsubscribe.
    /// </summary>
    [JsonPropertyName("subscriptions")]
    public List<string> SubscriptionIds { get; } = [];
}
