// <copyright file="IsActiveCommandResult.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Firefox.Profiler;

using System.Text.Json.Serialization;

/// <summary>
/// Result for getting whether the profiler is active using the moz:profiler.isActive command.
/// </summary>
public record IsActiveCommandResult : CommandResult
{
    /// <summary>
    /// Initializes a new instance of the <see cref="IsActiveCommandResult"/> class.
    /// </summary>
    [JsonConstructor]
    internal IsActiveCommandResult()
    {
    }

    /// <summary>
    /// Gets a value indicating whether the profiler is recording.
    /// </summary>
    [JsonPropertyName("active")]
    [JsonRequired]
    [JsonInclude]
    public bool IsActive { get; internal set; }
}
