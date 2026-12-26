// <copyright file="BreakpointLocation.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Firefox.Debugging;

using System.Text.Json.Serialization;

/// <summary>
/// The location in a script at which to set a breakpoint.
/// </summary>
public class BreakpointLocation
{
    /// <summary>
    /// Initializes a new instance of the <see cref="BreakpointLocation"/> class.
    /// </summary>
    /// <param name="url">The URL of the script.</param>
    /// <param name="lineNumber">The line of the script, where the first line is 1.</param>
    public BreakpointLocation(string url, ulong lineNumber)
    {
        this.Url = url;
        this.LineNumber = lineNumber;
    }

    /// <summary>
    /// Gets or sets the URL of the script.
    /// </summary>
    [JsonPropertyName("url")]
    public string Url { get; set; }

    /// <summary>
    /// Gets or sets the line of the script, where the first line is 1.
    /// </summary>
    [JsonPropertyName("line")]
    public ulong LineNumber { get; set; }

    /// <summary>
    /// Gets or sets the column of the line. When <see langword="null"/>, the browser chooses it.
    /// </summary>
    [JsonPropertyName("column")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ulong? ColumnNumber { get; set; }
}
