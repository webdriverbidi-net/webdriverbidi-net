// <copyright file="SetBreakpointCommandResult.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Firefox.Debugging;

using System.Text.Json.Serialization;

/// <summary>
/// Result for setting a breakpoint using the moz:debugging.setBreakpoint command.
/// </summary>
public record SetBreakpointCommandResult : CommandResult
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SetBreakpointCommandResult"/> class.
    /// </summary>
    [JsonConstructor]
    internal SetBreakpointCommandResult()
    {
    }

    /// <summary>
    /// Gets the ID of the breakpoint.
    /// </summary>
    [JsonPropertyName("breakpoint")]
    [JsonRequired]
    [JsonInclude]
    public string BreakpointId { get; internal set; } = string.Empty;
}
