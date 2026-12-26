// <copyright file="ListScriptsCommandResult.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Firefox.Debugging;

using System.Text.Json.Serialization;
using WebDriverBiDi.JsonConverters;

/// <summary>
/// Result for listing the scripts of a browsing context using the moz:debugging.listScripts command.
/// </summary>
public record ListScriptsCommandResult : CommandResult
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ListScriptsCommandResult"/> class.
    /// </summary>
    [JsonConstructor]
    internal ListScriptsCommandResult()
    {
    }

    /// <summary>
    /// Gets the read-only list of URLs of the scripts currently loaded in the browsing context.
    /// </summary>
    [JsonIgnore]
    public IList<string> ScriptUrls => this.SerializableScriptUrls.AsReadOnly();

    /// <summary>
    /// Gets or sets the list of URLs of the scripts currently loaded in the browsing context for serialization purposes.
    /// </summary>
    [JsonPropertyName("scripts")]
    [JsonRequired]
    [JsonInclude]
    [JsonConverter(typeof(NonNullElementListJsonConverter<string>))]
    internal List<string> SerializableScriptUrls { get; set; } = [];
}
