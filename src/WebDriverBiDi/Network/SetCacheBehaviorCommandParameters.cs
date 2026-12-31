// <copyright file="SetCacheBehaviorCommandParameters.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Network;

using System.Text.Json.Serialization;

/// <summary>
/// Provides parameters for the network.setCacheBehavior command.
/// </summary>
public class SetCacheBehaviorCommandParameters : CommandParameters<SetCacheBehaviorCommandResult>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SetCacheBehaviorCommandParameters"/> class.
    /// </summary>
    /// <param name="cacheBehavior">The <see cref="CacheBehavior"/> to set.</param>
    public SetCacheBehaviorCommandParameters(CacheBehavior cacheBehavior)
    {
        this.CacheBehavior = cacheBehavior;
    }

    /// <summary>
    /// Gets the method name of the command.
    /// </summary>
    [JsonIgnore]
    public override string MethodName => "network.setCacheBehavior";

    /// <summary>
    /// Gets or sets the behavior of the cache.
    /// </summary>
    [JsonPropertyName("cacheBehavior")]
    public CacheBehavior CacheBehavior { get; set; }

    /// <summary>
    /// Gets the contexts, if any, for which to set the cache behavior.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The protocol requires this property, when present, to contain at least one entry.
    /// An empty list therefore means "not specified": the property is omitted from the JSON
    /// payload entirely, and an empty array is never sent. Add entries to the list to scope
    /// the command.
    /// </para>
    /// <para>
    /// Without contexts, the command sets the behavior for every browsing context, and discards any behavior set for
    /// a particular one before.
    /// </para>
    /// <para>
    /// Each ID must be that of a top-level browsing context. The remote end rejects any other with an
    /// <c>invalid argument</c> error.
    /// </para>
    /// </remarks>
    [JsonIgnore]
    public List<string> BrowsingContextIds { get; } = [];

    /// <summary>
    /// Gets the contexts, if any, for which to set the cache behavior, for serialization purposes.
    /// </summary>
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
}
