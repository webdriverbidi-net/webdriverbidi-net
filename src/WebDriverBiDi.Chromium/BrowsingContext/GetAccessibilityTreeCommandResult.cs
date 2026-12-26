// <copyright file="GetAccessibilityTreeCommandResult.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Chromium.BrowsingContext;

using System.Text.Json.Serialization;

/// <summary>
/// Result for getting the accessibility tree of a browsing context using the goog:browsingContext.getAccessibilityTree command.
/// </summary>
public record GetAccessibilityTreeCommandResult : CommandResult
{
    /// <summary>
    /// Initializes a new instance of the <see cref="GetAccessibilityTreeCommandResult"/> class.
    /// </summary>
    [JsonConstructor]
    internal GetAccessibilityTreeCommandResult()
    {
    }

    /// <summary>
    /// Gets the root of the accessibility tree.
    /// </summary>
    [JsonPropertyName("root")]
    [JsonRequired]
    [JsonInclude]
    public AccessibilityNode Root { get; internal set; } = new();
}
