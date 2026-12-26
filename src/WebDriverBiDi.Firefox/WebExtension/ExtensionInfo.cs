// <copyright file="ExtensionInfo.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Firefox.WebExtension;

using System.Text.Json.Serialization;

/// <summary>
/// Provides information about a web extension installed in Firefox.
/// </summary>
public record ExtensionInfo
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ExtensionInfo"/> class.
    /// </summary>
    [JsonConstructor]
    internal ExtensionInfo()
    {
    }

    /// <summary>
    /// Gets the ID of the extension.
    /// </summary>
    [JsonPropertyName("id")]
    [JsonRequired]
    [JsonInclude]
    public string ExtensionId { get; internal set; } = string.Empty;

    /// <summary>
    /// Gets the name of the extension.
    /// </summary>
    [JsonPropertyName("name")]
    [JsonRequired]
    [JsonInclude]
    public string Name { get; internal set; } = string.Empty;

    /// <summary>
    /// Gets the version of the extension.
    /// </summary>
    [JsonPropertyName("version")]
    [JsonRequired]
    [JsonInclude]
    public string Version { get; internal set; } = string.Empty;

    /// <summary>
    /// Gets the version of the manifest format the extension uses.
    /// </summary>
    [JsonPropertyName("manifestVersion")]
    [JsonRequired]
    [JsonInclude]
    public ulong ManifestVersion { get; internal set; }

    /// <summary>
    /// Gets a value indicating whether the extension is active.
    /// </summary>
    [JsonPropertyName("isActive")]
    [JsonRequired]
    [JsonInclude]
    public bool IsActive { get; internal set; }

    /// <summary>
    /// Gets a value indicating whether the extension is a system extension.
    /// </summary>
    [JsonPropertyName("isSystem")]
    [JsonRequired]
    [JsonInclude]
    public bool IsSystem { get; internal set; }

    /// <summary>
    /// Gets a value indicating whether the extension is hidden.
    /// </summary>
    [JsonPropertyName("hidden")]
    [JsonRequired]
    [JsonInclude]
    public bool IsHidden { get; internal set; }

    /// <summary>
    /// Gets a value indicating whether the extension is temporarily installed.
    /// </summary>
    [JsonPropertyName("temporarilyInstalled")]
    [JsonRequired]
    [JsonInclude]
    public bool IsTemporarilyInstalled { get; internal set; }

    /// <summary>
    /// Gets the source URL of the extension, or <see langword="null"/> if the browser reported none. Firefox reports
    /// it only when system access is allowed.
    /// </summary>
    [JsonPropertyName("sourceURL")]
    [JsonInclude]
    public string? SourceUrl { get; internal set; }

    /// <summary>
    /// Gets the policy of the extension, or <see langword="null"/> if the browser reported none. Firefox reports it
    /// only when system access is allowed.
    /// </summary>
    [JsonPropertyName("policy")]
    [JsonInclude]
    public ExtensionPolicyInfo? Policy { get; internal set; }
}
