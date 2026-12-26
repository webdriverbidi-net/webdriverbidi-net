// <copyright file="RemoveBreakpointCommandParameters.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Firefox.Debugging;

using System.Text.Json.Serialization;

/// <summary>
/// Provides parameters for the moz:debugging.removeBreakpoint command.
/// </summary>
public class RemoveBreakpointCommandParameters : CommandParameters<RemoveBreakpointCommandResult>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="RemoveBreakpointCommandParameters"/> class.
    /// </summary>
    /// <param name="breakpointId">The ID of the breakpoint to remove.</param>
    public RemoveBreakpointCommandParameters(string breakpointId)
    {
        this.BreakpointId = breakpointId;
    }

    /// <summary>
    /// Gets the method name of the command.
    /// </summary>
    [JsonIgnore]
    public override string MethodName => "moz:debugging.removeBreakpoint";

    /// <summary>
    /// Gets or sets the ID of the breakpoint to remove.
    /// </summary>
    [JsonPropertyName("breakpoint")]
    public string BreakpointId { get; set; }
}
