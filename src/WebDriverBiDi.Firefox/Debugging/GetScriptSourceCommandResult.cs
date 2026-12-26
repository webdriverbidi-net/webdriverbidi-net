// <copyright file="GetScriptSourceCommandResult.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Firefox.Debugging;

using System.Text.Json.Serialization;

/// <summary>
/// Result for getting the source of a script using the moz:debugging.getScriptSource command.
/// </summary>
public record GetScriptSourceCommandResult : CommandResult
{
    /// <summary>
    /// Initializes a new instance of the <see cref="GetScriptSourceCommandResult"/> class.
    /// </summary>
    [JsonConstructor]
    internal GetScriptSourceCommandResult()
    {
    }

    /// <summary>
    /// Gets the source text of the script.
    /// </summary>
    [JsonPropertyName("source")]
    [JsonRequired]
    [JsonInclude]
    public string Source { get; internal set; } = string.Empty;
}
