// <copyright file="StackFrame.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Script;

using System.Text.Json.Serialization;

/// <summary>
/// Represents a frame within a stack trace for a script.
/// </summary>
public record StackFrame
{
    /// <summary>
    /// Initializes a new instance of the <see cref="StackFrame"/> class.
    /// </summary>
    [JsonConstructor]
    internal StackFrame()
    {
    }

    /// <summary>
    /// Gets the name of the function for this stack frame.
    /// </summary>
    [JsonPropertyName("functionName")]
    [JsonRequired]
    [JsonInclude]
    public string FunctionName { get; internal set; } = string.Empty;

    /// <summary>
    /// Gets the zero-based line number for this stack frame.
    /// </summary>
    [JsonPropertyName("lineNumber")]
    [JsonRequired]
    [JsonInclude]
    public ulong LineNumber { get; internal set; }

    /// <summary>
    /// Gets the zero-based column number for this stack frame.
    /// </summary>
    [JsonPropertyName("columnNumber")]
    [JsonRequired]
    [JsonInclude]
    public ulong ColumnNumber { get; internal set; }

    /// <summary>
    /// Gets the URL for this stack frame.
    /// </summary>
    [JsonPropertyName("url")]
    [JsonRequired]
    [JsonInclude]
    public string Url { get; internal set; } = string.Empty;
}
