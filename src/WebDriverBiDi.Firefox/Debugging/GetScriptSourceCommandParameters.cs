// <copyright file="GetScriptSourceCommandParameters.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Firefox.Debugging;

using System.Text.Json.Serialization;

/// <summary>
/// Provides parameters for the moz:debugging.getScriptSource command.
/// </summary>
public class GetScriptSourceCommandParameters : CommandParameters<GetScriptSourceCommandResult>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="GetScriptSourceCommandParameters"/> class.
    /// </summary>
    /// <param name="browsingContextId">The ID of the browsing context whose script source to get.</param>
    /// <param name="scriptUrl">The URL of the script.</param>
    public GetScriptSourceCommandParameters(string browsingContextId, string scriptUrl)
    {
        this.BrowsingContextId = browsingContextId;
        this.ScriptUrl = scriptUrl;
    }

    /// <summary>
    /// Gets the method name of the command.
    /// </summary>
    [JsonIgnore]
    public override string MethodName => "moz:debugging.getScriptSource";

    /// <summary>
    /// Gets or sets the ID of the browsing context whose script source to get.
    /// </summary>
    [JsonPropertyName("context")]
    public string BrowsingContextId { get; set; }

    /// <summary>
    /// Gets or sets the URL of the script.
    /// </summary>
    [JsonPropertyName("scriptUrl")]
    public string ScriptUrl { get; set; }
}
