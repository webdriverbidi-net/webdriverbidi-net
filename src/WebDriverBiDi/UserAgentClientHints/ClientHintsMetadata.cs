// <copyright file="ClientHintsMetadata.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.UserAgentClientHints;

using System.Text.Json.Serialization;

/// <summary>
/// Provides the client hints metadata with which to override the values the browser reports.
/// </summary>
public class ClientHintsMetadata
{
    /// <summary>
    /// Gets or sets the list of brands for overriding client hints.
    /// </summary>
    /// <remarks>
    /// This list is deliberately nullable and settable, because the emulation branches on whether
    /// the member is present rather than on what it contains: an absent member leaves the brands
    /// the browser reports for itself in place, while a member present as an empty list overrides
    /// them with no brands at all. Leave this property <see langword="null"/> to keep the browser's
    /// own value; set it to an empty list to override it with none.
    /// </remarks>
    [JsonPropertyName("brands")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<BrandVersion>? Brands { get; set; }

    /// <summary>
    /// Gets or sets the list of full versions for overriding client hints.
    /// </summary>
    /// <remarks>
    /// This list is deliberately nullable and settable, because the emulation branches on whether
    /// the member is present rather than on what it contains: an absent member leaves the full
    /// version list the browser reports for itself in place, while a member present as an empty
    /// list overrides it with no entries at all. Leave this property <see langword="null"/> to keep
    /// the browser's own value; set it to an empty list to override it with none.
    /// </remarks>
    [JsonPropertyName("fullVersionList")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<BrandVersion>? FullVersionList { get; set; }

    /// <summary>
    /// Gets or sets the platform for overriding client hints.
    /// </summary>
    [JsonPropertyName("platform")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Platform { get; set; }

    /// <summary>
    /// Gets or sets the platform version for overriding client hints.
    /// </summary>
    [JsonPropertyName("platformVersion")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? PlatformVersion { get; set; }

    /// <summary>
    /// Gets or sets the architecture for overriding client hints.
    /// </summary>
    [JsonPropertyName("architecture")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Architecture { get; set; }

    /// <summary>
    /// Gets or sets the model for overriding client hints.
    /// </summary>
    [JsonPropertyName("model")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Model { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the overridden client hints indicate a mobile user agent.
    /// </summary>
    [JsonPropertyName("mobile")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? Mobile { get; set; }

    /// <summary>
    /// Gets or sets the bit-ness for overriding client hints.
    /// </summary>
    [JsonPropertyName("bitness")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Bitness { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the overridden client hints indicate a WOW64 user agent.
    /// </summary>
    [JsonPropertyName("wow64")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? Wow64 { get; set; }

    /// <summary>
    /// Gets the list of form factors for overriding client hints.
    /// </summary>
    /// <remarks>
    /// When the list is empty, the property is omitted from the JSON payload entirely; an empty
    /// array is never sent. Unlike <see cref="Brands"/> and <see cref="FullVersionList"/>, form factors
    /// are not part of the emulated client hints the specification defines, so an absent member and an
    /// empty one have the same effect.
    /// </remarks>
    [JsonIgnore]
    public List<string> FormFactors { get; } = [];

    /// <summary>
    /// Gets the list of form factors for serialization purposes.
    /// </summary>
    [JsonPropertyName("formFactors")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonInclude]
    internal List<string>? SerializableFormFactors
    {
        get
        {
            if (this.FormFactors.Count == 0)
            {
                return null;
            }

            return this.FormFactors;
        }
    }
}
