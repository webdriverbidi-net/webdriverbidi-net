// <copyright file="PausedEventArgs.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Firefox.Debugging;

using System.Text.Json.Serialization;
using WebDriverBiDi.JsonConverters;

/// <summary>
/// Object containing event data for the event raised when the debugger pauses a script.
/// </summary>
public record PausedEventArgs : WebDriverBiDiEventArgs
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PausedEventArgs"/> class.
    /// </summary>
    [JsonConstructor]
    public PausedEventArgs()
    {
    }

    /// <summary>
    /// Gets the ID of the browsing context whose script is paused.
    /// </summary>
    [JsonPropertyName("context")]
    [JsonRequired]
    [JsonInclude]
    public string BrowsingContextId { get; internal set; } = string.Empty;

    /// <summary>
    /// Gets the URL of the paused script.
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

    /// <summary>
    /// Gets the read-only list of call frames of the paused script, starting with the innermost.
    /// </summary>
    [JsonIgnore]
    public IList<CallFrame> CallFrames => this.SerializableCallFrames.AsReadOnly();

    /// <summary>
    /// Gets or sets the list of call frames of the paused script, starting with the innermost for serialization purposes.
    /// </summary>
    [JsonPropertyName("callFrames")]
    [JsonRequired]
    [JsonInclude]
    [JsonConverter(typeof(NonNullElementListJsonConverter<CallFrame>))]
    internal List<CallFrame> SerializableCallFrames { get; set; } = [];
}
