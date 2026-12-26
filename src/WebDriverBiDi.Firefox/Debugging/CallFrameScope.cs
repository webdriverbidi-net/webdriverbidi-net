// <copyright file="CallFrameScope.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Firefox.Debugging;

using System.Collections.ObjectModel;
using System.Text.Json.Serialization;
using WebDriverBiDi.JsonConverters;

/// <summary>
/// A scope visible in a call frame of a script paused by the debugger.
/// </summary>
public record CallFrameScope
{
    /// <summary>
    /// Initializes a new instance of the <see cref="CallFrameScope"/> class.
    /// </summary>
    [JsonConstructor]
    internal CallFrameScope()
    {
    }

    /// <summary>
    /// Gets the type of the scope, as Firefox names it.
    /// </summary>
    [JsonPropertyName("type")]
    [JsonRequired]
    [JsonInclude]
    public string ScopeType { get; internal set; } = string.Empty;

    /// <summary>
    /// Gets the read-only dictionary of the variables of the scope, by name.
    /// </summary>
    [JsonIgnore]
    public ReadOnlyDictionary<string, ScopeVariable> Variables => new(this.SerializableVariables);

    /// <summary>
    /// Gets or sets the dictionary of the variables of the scope for serialization purposes.
    /// </summary>
    [JsonPropertyName("variables")]
    [JsonRequired]
    [JsonInclude]
    [JsonConverter(typeof(NonNullValueDictionaryJsonConverter<ScopeVariable>))]
    internal Dictionary<string, ScopeVariable> SerializableVariables { get; set; } = [];
}
