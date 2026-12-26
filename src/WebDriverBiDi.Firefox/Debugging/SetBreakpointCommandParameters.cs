// <copyright file="SetBreakpointCommandParameters.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Firefox.Debugging;

using System.Text.Json.Serialization;

/// <summary>
/// Provides parameters for the moz:debugging.setBreakpoint command.
/// </summary>
public class SetBreakpointCommandParameters : CommandParameters<SetBreakpointCommandResult>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SetBreakpointCommandParameters"/> class.
    /// </summary>
    /// <param name="location">The location at which to set the breakpoint.</param>
    public SetBreakpointCommandParameters(BreakpointLocation location)
    {
        this.Location = location;
    }

    /// <summary>
    /// Gets the method name of the command.
    /// </summary>
    [JsonIgnore]
    public override string MethodName => "moz:debugging.setBreakpoint";

    /// <summary>
    /// Gets or sets the location at which to set the breakpoint.
    /// </summary>
    [JsonPropertyName("location")]
    public BreakpointLocation Location { get; set; }
}
