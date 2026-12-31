// <copyright file="CallFrameLocation.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Firefox.Debugging;

using System.Text.Json.Serialization;

/// <summary>
/// The location in a script at which a call frame is paused.
/// </summary>
public record CallFrameLocation
{
    /// <summary>
    /// Initializes a new instance of the <see cref="CallFrameLocation"/> class.
    /// </summary>
    [JsonConstructor]
    internal CallFrameLocation()
    {
    }

    /// <summary>
    /// Gets the URL of the script.
    /// </summary>
    [JsonPropertyName("url")]
    [JsonRequired]
    [JsonInclude]
    public string Url { get; internal set; } = string.Empty;

    /// <summary>
    /// Gets the line of the script, where the first line is 1.
    /// </summary>
    /// <remarks>
    /// For a script inside an HTML page, lines count from the start of the page.
    /// </remarks>
    [JsonPropertyName("line")]
    [JsonRequired]
    [JsonInclude]
    public ulong LineNumber { get; internal set; }

    /// <summary>
    /// Gets the column of the line, where the first column is 1.
    /// </summary>
    [JsonPropertyName("column")]
    [JsonRequired]
    [JsonInclude]
    public ulong ColumnNumber { get; internal set; }
}
