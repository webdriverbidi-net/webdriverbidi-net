// <copyright file="ExtensionPolicyInfo.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Firefox.WebExtension;

using System.Text.Json.Serialization;
using WebDriverBiDi.JsonConverters;

/// <summary>
/// Provides information about the policy of a web extension installed in Firefox.
/// </summary>
public record ExtensionPolicyInfo
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ExtensionPolicyInfo"/> class.
    /// </summary>
    [JsonConstructor]
    internal ExtensionPolicyInfo()
    {
    }

    /// <summary>
    /// Gets the UUID of the extension.
    /// </summary>
    [JsonPropertyName("uuid")]
    [JsonRequired]
    [JsonInclude]
    public string Uuid { get; internal set; } = string.Empty;

    /// <summary>
    /// Gets the base URL of the extension.
    /// </summary>
    [JsonPropertyName("baseURL")]
    [JsonRequired]
    [JsonInclude]
    public string BaseUrl { get; internal set; } = string.Empty;

    /// <summary>
    /// Gets the URL of the root of the extension.
    /// </summary>
    [JsonPropertyName("extensionURL")]
    [JsonRequired]
    [JsonInclude]
    public string ExtensionUrl { get; internal set; } = string.Empty;

    /// <summary>
    /// Gets the read-only list of background scripts of the extension.
    /// </summary>
    [JsonIgnore]
    public IList<string> BackgroundScripts => this.SerializableBackgroundScripts.AsReadOnly();

    /// <summary>
    /// Gets or sets the list of background scripts for serialization purposes.
    /// </summary>
    [JsonPropertyName("backgroundScripts")]
    [JsonRequired]
    [JsonInclude]
    [JsonConverter(typeof(NonNullElementListJsonConverter<string>))]
    internal List<string> SerializableBackgroundScripts { get; set; } = [];
}
