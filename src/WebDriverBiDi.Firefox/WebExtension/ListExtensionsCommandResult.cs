// <copyright file="ListExtensionsCommandResult.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Firefox.WebExtension;

using System.Text.Json.Serialization;
using WebDriverBiDi.JsonConverters;

/// <summary>
/// Result for listing the installed web extensions using the webExtension.moz:listExtensions command.
/// </summary>
public record ListExtensionsCommandResult : CommandResult
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ListExtensionsCommandResult"/> class.
    /// </summary>
    [JsonConstructor]
    internal ListExtensionsCommandResult()
    {
    }

    /// <summary>
    /// Gets the read-only list of installed extensions. Firefox leaves hidden extensions out.
    /// </summary>
    [JsonIgnore]
    public IList<ExtensionInfo> Extensions => this.SerializableExtensions.AsReadOnly();

    /// <summary>
    /// Gets or sets the list of installed extensions for serialization purposes.
    /// </summary>
    [JsonPropertyName("extensions")]
    [JsonRequired]
    [JsonInclude]
    [JsonConverter(typeof(NonNullElementListJsonConverter<ExtensionInfo>))]
    internal List<ExtensionInfo> SerializableExtensions { get; set; } = [];
}
