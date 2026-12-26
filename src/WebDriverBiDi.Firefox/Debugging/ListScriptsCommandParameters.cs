// <copyright file="ListScriptsCommandParameters.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Firefox.Debugging;

using System.Text.Json.Serialization;

/// <summary>
/// Provides parameters for the moz:debugging.listScripts command.
/// </summary>
public class ListScriptsCommandParameters : CommandParameters<ListScriptsCommandResult>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ListScriptsCommandParameters"/> class.
    /// </summary>
    /// <param name="browsingContextId">The ID of the browsing context whose scripts to list.</param>
    public ListScriptsCommandParameters(string browsingContextId)
    {
        this.BrowsingContextId = browsingContextId;
    }

    /// <summary>
    /// Gets the method name of the command.
    /// </summary>
    [JsonIgnore]
    public override string MethodName => "moz:debugging.listScripts";

    /// <summary>
    /// Gets or sets the ID of the browsing context whose scripts to list.
    /// </summary>
    [JsonPropertyName("context")]
    public string BrowsingContextId { get; set; }
}
