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
    /// <param name="lineNumber">The line of the script, where the first line is 1. For a script inside an HTML page, lines count from the start of the page.</param>
    /// <param name="url">The URL of the script.</param>
    public SetBreakpointCommandParameters(ulong lineNumber, string url)
    {
        this.LineNumber = lineNumber;
        this.Url = url;
    }

    /// <summary>
    /// Gets the method name of the command.
    /// </summary>
    [JsonIgnore]
    public override string MethodName => "moz:debugging.setBreakpoint";

    /// <summary>
    /// Gets or sets the line of the script at which to set the breakpoint, where the first line is 1.
    /// </summary>
    /// <remarks>
    /// For a script inside an HTML page, lines count from the start of the page.
    /// </remarks>
    [JsonIgnore]
    public ulong LineNumber { get; set; }

    /// <summary>
    /// Gets or sets the URL of the script in which to set the breakpoint.
    /// </summary>
    [JsonIgnore]
    public string Url { get; set; }

    /// <summary>
    /// Gets or sets the column of the line, where the first column is 1. When <see langword="null"/>, the browser
    /// chooses it.
    /// </summary>
    /// <remarks>
    /// The script can pause only at certain columns, such as the start of a statement. Firefox accepts any other
    /// column without an error, but the script then never pauses at the breakpoint.
    /// </remarks>
    [JsonIgnore]
    public ulong? ColumnNumber { get; set; }

    /// <summary>
    /// Gets the location at which to set the breakpoint, for serialization purposes.
    /// </summary>
    [JsonPropertyName("location")]
    [JsonInclude]
    internal Dictionary<string, object> SerializableLocation
    {
        get
        {
            Dictionary<string, object> location = new()
            {
                ["line"] = this.LineNumber,
                ["url"] = this.Url,
            };
            if (this.ColumnNumber is ulong columnNumber)
            {
                location["column"] = columnNumber;
            }

            return location;
        }
    }
}
