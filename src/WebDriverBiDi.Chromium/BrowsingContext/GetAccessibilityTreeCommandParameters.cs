// <copyright file="GetAccessibilityTreeCommandParameters.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Chromium.BrowsingContext;

using System.Text.Json.Serialization;

/// <summary>
/// Provides parameters for the goog:browsingContext.getAccessibilityTree command.
/// </summary>
public class GetAccessibilityTreeCommandParameters : CommandParameters<GetAccessibilityTreeCommandResult>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="GetAccessibilityTreeCommandParameters"/> class.
    /// </summary>
    /// <param name="browsingContextId">The ID of the top-level browsing context whose accessibility tree to get.</param>
    public GetAccessibilityTreeCommandParameters(string browsingContextId)
    {
        this.BrowsingContextId = browsingContextId;
    }

    /// <summary>
    /// Gets the method name of the command.
    /// </summary>
    [JsonIgnore]
    public override string MethodName => "goog:browsingContext.getAccessibilityTree";

    /// <summary>
    /// Gets or sets the ID of the top-level browsing context whose accessibility tree to get.
    /// </summary>
    [JsonPropertyName("context")]
    public string BrowsingContextId { get; set; }
}
