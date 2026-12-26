// <copyright file="ResumedEventArgs.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Firefox.Debugging;

using System.Text.Json.Serialization;

/// <summary>
/// Object containing event data for the event raised when a paused script resumes.
/// </summary>
public record ResumedEventArgs : WebDriverBiDiEventArgs
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ResumedEventArgs"/> class.
    /// </summary>
    [JsonConstructor]
    internal ResumedEventArgs()
    {
    }

    /// <summary>
    /// Gets the ID of the browsing context whose script resumed.
    /// </summary>
    [JsonPropertyName("context")]
    [JsonRequired]
    [JsonInclude]
    public string BrowsingContextId { get; internal set; } = string.Empty;
}
