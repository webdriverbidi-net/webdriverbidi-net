// <copyright file="StopCommandResult.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Firefox.Profiler;

using System.Text.Json.Serialization;

/// <summary>
/// Result for stopping the profiler using the moz:profiler.stop command.
/// </summary>
public record StopCommandResult : CommandResult
{
    /// <summary>
    /// Initializes a new instance of the <see cref="StopCommandResult"/> class.
    /// </summary>
    [JsonConstructor]
    internal StopCommandResult()
    {
    }

    /// <summary>
    /// Gets the path of the file in which Firefox saved the profile, or <see langword="null"/> if it saved none, because the recording was discarded or the profiler was not active.
    /// </summary>
    [JsonPropertyName("path")]
    [JsonRequired]
    [JsonInclude]
    public string? ProfilePath { get; internal set; }
}
