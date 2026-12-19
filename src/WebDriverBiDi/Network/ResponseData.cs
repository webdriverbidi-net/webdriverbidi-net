// <copyright file="ResponseData.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Network;

using System.Text.Json;
using System.Text.Json.Serialization;
using WebDriverBiDi.Internal;
using WebDriverBiDi.JsonConverters;

/// <summary>
/// Data of a network response.
/// </summary>
public record ResponseData
{
    private List<ReadOnlyHeader>? readOnlyHeaders;
    private List<AuthChallenge>? authChallenges;

    /// <summary>
    /// Initializes a new instance of the <see cref="ResponseData"/> class.
    /// </summary>
    [JsonConstructor]
    internal ResponseData()
    {
        this.AdditionalData = ReceivedDataDictionary.EmptyDictionary;
    }

    /// <summary>
    /// Gets the URL of the response.
    /// </summary>
    [JsonPropertyName("url")]
    [JsonRequired]
    [JsonInclude]
    public string Url { get; internal set; } = string.Empty;

    /// <summary>
    /// Gets the protocol of the response.
    /// </summary>
    [JsonPropertyName("protocol")]
    [JsonRequired]
    [JsonInclude]
    public string Protocol { get; internal set; } = string.Empty;

    /// <summary>
    /// Gets the status code of the response. In a <see cref="NetworkModule.OnAuthRequired"/> event from Chrome 159
    /// or earlier, the status code is not available, and this is zero.
    /// </summary>
    [JsonPropertyName("status")]
    [JsonRequired]
    [JsonInclude]
    [JsonConverter(typeof(ResponseStatusJsonConverter))]
    public ulong Status { get; internal set; } = 0;

    /// <summary>
    /// Gets the status text of the response.
    /// </summary>
    [JsonPropertyName("statusText")]
    [JsonRequired]
    [JsonInclude]
    public string StatusText { get; internal set; } = string.Empty;

    /// <summary>
    /// Gets a value indicating whether the response was retrieved from the cache.
    /// </summary>
    [JsonPropertyName("fromCache")]
    [JsonRequired]
    [JsonInclude]
    public bool FromCache { get; internal set; }

    /// <summary>
    /// Gets the headers of the response.
    /// </summary>
    [JsonIgnore]
    public IList<ReadOnlyHeader> Headers
    {
        get
        {
            // Project once, atomically: the read-only list is built and assigned in a single step so a
            // concurrent first read (for example from a RunHandlerAsynchronously handler on the thread
            // pool) can never observe a half-populated list.
            return (this.readOnlyHeaders ??= this.SerializableHeaders.ConvertAll(header => new ReadOnlyHeader(header))).AsReadOnly();
        }
    }

    /// <summary>
    /// Gets the MIME type of the response.
    /// </summary>
    [JsonPropertyName("mimeType")]
    [JsonRequired]
    [JsonInclude]
    public string MimeType { get; internal set; } = string.Empty;

    /// <summary>
    /// Gets the count of the bytes received in the response.
    /// </summary>
    [JsonPropertyName("bytesReceived")]
    [JsonRequired]
    [JsonInclude]
    public ulong BytesReceived { get; internal set; } = 0;

    /// <summary>
    /// Gets the size, in bytes, of the headers in the response.
    /// </summary>
    [JsonPropertyName("headersSize")]
    [JsonRequired]
    [JsonInclude]
    public ulong? HeadersSize { get; internal set; }

    /// <summary>
    /// Gets the size, in bytes, of the body in the response.
    /// </summary>
    [JsonPropertyName("bodySize")]
    [JsonRequired]
    [JsonInclude]
    public ulong? BodySize { get; internal set; }

    /// <summary>
    /// Gets the content of the response.
    /// </summary>
    [JsonPropertyName("content")]
    [JsonRequired]
    [JsonInclude]
    public ResponseContent Content { get; internal set; } = ResponseContent.Empty;

    /// <summary>
    /// Gets the list of authorization challenges in the response, if any.
    /// </summary>
    [JsonIgnore]
    public IList<AuthChallenge>? AuthChallenges
    {
        get
        {
            // Build once, then publish: the list is fully materialized before it is assigned to the
            // field, so a concurrent first read (for example from a RunHandlerAsynchronously handler on
            // the thread pool) can never observe a half-populated list — the same build-then-publish
            // invariant as Headers above.
            if (this.authChallenges is null && this.SerializableAuthChallenges is not null)
            {
                this.authChallenges = [.. this.SerializableAuthChallenges];
            }

            return this.authChallenges?.AsReadOnly();
        }
    }

    /// <summary>
    /// Gets the read-only dictionary containing extension properties received in this response,
    /// such as vendor-prefixed fields (for example, Chromium's <c>goog:</c> properties) that are
    /// not part of the WebDriver BiDi specification.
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
    /// Gets or sets the list of authorization challenges in the response, if any.
    /// </summary>
    [JsonPropertyName("authChallenges")]
    [JsonInclude]
    [JsonConverter(typeof(NonNullElementListJsonConverter<AuthChallenge>))]
    internal List<AuthChallenge>? SerializableAuthChallenges { get; set; }

    /// <summary>
    /// Gets or sets the headers of the response for serialization purposes.
    /// </summary>
    [JsonPropertyName("headers")]
    [JsonRequired]
    [JsonInclude]
    [JsonConverter(typeof(NonNullElementListJsonConverter<Header>))]
    internal List<Header> SerializableHeaders { get; set; } = [];

    /// <summary>
    /// Gets or sets the extension properties of this response for serialization purposes.
    /// </summary>
    [JsonExtensionData]
    [JsonInclude]
    internal Dictionary<string, JsonElement> SerializableAdditionalData { get; set; } = [];
}
