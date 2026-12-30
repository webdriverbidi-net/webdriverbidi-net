// <copyright file="ContextLocator.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.BrowsingContext;

using System.Text.Json.Serialization;

/// <summary>
/// Represents a locator for locating context nodes of given browsing contexts like, for example, the iframe element
/// hosting a BrowsingContext in the iframe.
/// </summary>
public class ContextLocator : Locator
{
    private readonly string type = "context";
    private readonly Dictionary<string, string> contextAttributes = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="ContextLocator"/> class.
    /// </summary>
    /// <param name="browsingContextId">The ID of the browsing context for which to locate the context node.</param>
    public ContextLocator(string browsingContextId)
        : base()
    {
        this.BrowsingContextId = browsingContextId;
    }

    /// <summary>
    /// Gets the type of locator.
    /// </summary>
    [JsonPropertyName("type")]
    public override string Type => this.type;

    /// <summary>
    /// Gets or sets the ID of the browsing context for which to get the context node.
    /// </summary>
    /// <remarks>
    /// The remote end rejects the command unless this is a direct child of the browsing context being searched.
    /// </remarks>
    [JsonIgnore]
    public string BrowsingContextId { get => this.contextAttributes["context"]; set => this.contextAttributes["context"] = value; }

    /// <summary>
    /// Gets the context attributes to use in locating nodes, for serialization purposes.
    /// </summary>
    [JsonPropertyName("value")]
    [JsonInclude]
    internal Dictionary<string, string> SerializableValue => this.contextAttributes;
}
