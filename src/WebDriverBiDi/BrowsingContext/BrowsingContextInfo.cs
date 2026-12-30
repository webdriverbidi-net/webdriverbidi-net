// <copyright file="BrowsingContextInfo.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.BrowsingContext;

using System.Text.Json;
using System.Text.Json.Serialization;
using WebDriverBiDi.Internal;
using WebDriverBiDi.JsonConverters;
using WebDriverBiDi.Protocol;

/// <summary>
/// Provides information about a browsing context.
/// </summary>
public record BrowsingContextInfo : IExtensibleEventPayload
{
    /// <summary>
    /// Initializes a new instance of the <see cref="BrowsingContextInfo"/> class.
    /// </summary>
    [JsonConstructor]
    internal BrowsingContextInfo()
    {
        this.AdditionalData = ReceivedDataDictionary.EmptyDictionary;
    }

    /// <summary>
    /// Gets the ID of the browsing context.
    /// </summary>
    [JsonPropertyName("context")]
    [JsonRequired]
    [JsonInclude]
    public string BrowsingContextId { get; internal set; } = string.Empty;

    /// <summary>
    /// Gets the ID of the client window that contains this browsing context.
    /// </summary>
    [JsonPropertyName("clientWindow")]
    [JsonRequired]
    [JsonInclude]
    public string ClientWindowId { get; internal set; } = string.Empty;

    /// <summary>
    /// Gets the browsing context ID of the original opener of this browsing context.
    /// </summary>
    [JsonPropertyName("originalOpener")]
    [JsonRequired]
    [JsonInclude]
    public string? OriginalOpenerId { get; internal set; } = null;

    /// <summary>
    /// Gets the URL of the browsing context.
    /// </summary>
    [JsonPropertyName("url")]
    [JsonRequired]
    [JsonInclude]
    public string Url { get; internal set; } = string.Empty;

    /// <summary>
    /// Gets the ID of the user context of the browsing context.
    /// </summary>
    [JsonPropertyName("userContext")]
    [JsonRequired]
    [JsonInclude]
    public string UserContextId { get; internal set; } = string.Empty;

    /// <summary>
    /// Gets the read-only list of child browsing contexts for this browsing context, or
    /// <see langword="null"/> if the child contexts were not enumerated. The protocol returns
    /// <see langword="null"/> when the tree is not walked to this depth, such as in a
    /// <c>browsingContext.contextCreated</c> event or a <c>browsingContext.getTree</c> command
    /// with a maximum depth of zero. An empty list, by contrast, means the context was enumerated
    /// and has no children.
    /// </summary>
    [JsonIgnore]
    public IList<BrowsingContextInfo>? Children => this.SerializableChildren?.AsReadOnly();

    /// <summary>
    /// Gets the ID of the parent browsing context of this browsing context.
    /// </summary>
    [JsonPropertyName("parent")]
    [JsonInclude]
    public string? ParentId { get; internal set; }

    /// <summary>
    /// Gets the title of the document located in the browsing context for top-level
    /// browsing contexts.
    /// </summary>
    [JsonPropertyName("title")]
    [JsonInclude]
    public string? Title { get; internal set; }

    /// <summary>
    /// Gets read-only dictionary of additional properties deserialized with this browsing context information.
    /// </summary>
    [JsonIgnore]
    public ReceivedDataDictionary AdditionalData
    {
        get
        {
            if (this.SerializableAdditionalData.Count > 0 && field.Count == 0)
            {
                field = JsonConverterUtilities.ConvertIncomingExtensionData(this.SerializableAdditionalData);
            }

            return field;
        }
    }

    /// <summary>
    /// Gets or sets the list of child browsing contexts for this browsing context, or
    /// <see langword="null"/> when the protocol did not enumerate them. The <c>children</c>
    /// property is required by the protocol but its value is nullable
    /// (<c>browsingContext.InfoList / null</c>).
    /// </summary>
    [JsonPropertyName("children")]
    [JsonRequired]
    [JsonInclude]
    [JsonConverter(typeof(NonNullElementListJsonConverter<BrowsingContextInfo>))]
    internal List<BrowsingContextInfo>? SerializableChildren { get; set; }

    /// <summary>
    /// Gets or sets additional properties deserialized with this browsing context information.
    /// </summary>
    [JsonExtensionData]
    [JsonInclude]
    internal Dictionary<string, JsonElement> SerializableAdditionalData { get; set; } = [];
}
