// <copyright file="AccessibilityNode.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Chromium.BrowsingContext;

using System.Collections.ObjectModel;
using System.Text.Json.Serialization;
using WebDriverBiDi.JsonConverters;

/// <summary>
/// A node of an accessibility tree, with its descendants.
/// </summary>
public record AccessibilityNode
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AccessibilityNode"/> class.
    /// </summary>
    [JsonConstructor]
    internal AccessibilityNode()
    {
    }

    /// <summary>
    /// Gets the ID of the accessibility node. It is not the ID of a DOM node; see <see cref="SharedId"/>.
    /// </summary>
    [JsonPropertyName("accessibilityId")]
    [JsonRequired]
    [JsonInclude]
    public string AccessibilityId { get; internal set; } = string.Empty;

    /// <summary>
    /// Gets the read-only list of the children of the node.
    /// </summary>
    [JsonIgnore]
    public IList<AccessibilityNode> Children => this.SerializableChildren.AsReadOnly();

    /// <summary>
    /// Gets the role of the node, such as <c>button</c>, or <see langword="null"/> if the browser reported none.
    /// </summary>
    [JsonPropertyName("role")]
    [JsonInclude]
    public string? Role { get; internal set; }

    /// <summary>
    /// Gets the accessible name of the node, or <see langword="null"/> if it has none.
    /// </summary>
    [JsonPropertyName("name")]
    [JsonInclude]
    public string? Name { get; internal set; }

    /// <summary>
    /// Gets the read-only dictionary of the other accessibility properties of the node, such as <c>focusable</c>, or
    /// <see langword="null"/> if the browser reported none. The value of a property that relates the node to others,
    /// such as <c>labelledby</c>, is their shared IDs, separated by spaces.
    /// </summary>
    [JsonIgnore]
    public ReadOnlyDictionary<string, string>? Properties => this.SerializableProperties is null ? null : new(this.SerializableProperties);

    /// <summary>
    /// Gets the shared ID of the DOM node of the accessibility node, or <see langword="null"/> if it has none.
    /// </summary>
    [JsonPropertyName("sharedId")]
    [JsonInclude]
    public string? SharedId { get; internal set; }

    /// <summary>
    /// Gets or sets the list of the children of the node for serialization purposes.
    /// </summary>
    [JsonPropertyName("children")]
    [JsonRequired]
    [JsonInclude]
    [JsonConverter(typeof(NonNullElementListJsonConverter<AccessibilityNode>))]
    internal List<AccessibilityNode> SerializableChildren { get; set; } = [];

    /// <summary>
    /// Gets or sets the dictionary of the other accessibility properties of the node for serialization purposes.
    /// </summary>
    [JsonPropertyName("properties")]
    [JsonInclude]
    [JsonConverter(typeof(NonNullValueDictionaryJsonConverter<string>))]
    internal Dictionary<string, string>? SerializableProperties { get; set; }
}
