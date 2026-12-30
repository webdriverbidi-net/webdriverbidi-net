// <copyright file="IncomingMessage.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Protocol;

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using WebDriverBiDi.Internal;

/// <summary>
/// Represents a message being received over the wire from the WebDriverBiDi protocol.
/// </summary>
public class IncomingMessage : IDisposable
{
    // Parsing a document does not recurse, so it is safe at any depth, and is left unlimited. A message whose
    // payload is nested more deeply than the transport allows is therefore still recognized for what it is,
    // and fails when its payload is deserialized: a command response fails its command at once, rather than
    // being discarded as an unknown message and leaving its command to time out.
    private static readonly JsonDocumentOptions DocumentOptions = new() { MaxDepth = int.MaxValue };

    private readonly IMemoryOwner<byte> memoryOwner;
    private readonly Func<JsonDocument, JsonDocument?>? documentTransformer;
    private JsonDocument? document;
    private JsonElement payloadElement = default;
    private IncomingMessageKind messagePacketType = IncomingMessageKind.Uninitialized;
    private string? cachedText;
    private bool isDisposed = false;

    /// <summary>
    /// Initializes a new instance of the <see cref="IncomingMessage"/> class.
    /// </summary>
    /// <param name="owner">
    /// The <see cref="IMemoryOwner{T}"/> whose <see cref="IMemoryOwner{T}.Memory"/> contains the
    /// incoming message bytes. This instance takes ownership and will dispose it on disposal.
    /// </param>
    /// <param name="length">The length, in bytes, of the incoming message within the owner's buffer.</param>
    /// <param name="documentTransformer">
    /// An optional transforming function that converts the parsed <see cref="JsonDocument"/> to another,
    /// or returns <see langword="null"/> to indicate the message should be silently discarded. The function
    /// may return the document it was given unchanged. The function does not take ownership of the document
    /// it is given and must not keep a reference to it: this message disposes that document when the
    /// function returns <see langword="null"/>, returns a different document, or throws. A document the
    /// function returns becomes owned by this message and is disposed when the message is disposed. An
    /// exception thrown by the function propagates from <see cref="Parse"/>.
    /// </param>
    public IncomingMessage(IMemoryOwner<byte> owner, int length, Func<JsonDocument, JsonDocument?>? documentTransformer = null)
    {
        this.memoryOwner = owner;
        this.MessageLength = length;
        this.documentTransformer = documentTransformer;
    }

    /// <summary>
    /// Gets the raw data of the incoming message as a read-only slice of the owner's buffer.
    /// </summary>
    public ReadOnlyMemory<byte> MessageData => this.memoryOwner.Memory.Slice(0, this.MessageLength);

    /// <summary>
    /// Gets the length, in bytes, of the incoming message.
    /// </summary>
    public int MessageLength { get; }

    /// <summary>
    /// Gets the content of the incoming message as a UTF-8 string.
    /// </summary>
    public string MessageText
    {
        get
        {
            return this.cachedText ??= BufferUtilities.GetUtf8String(this.memoryOwner.Memory.Slice(0, this.MessageLength));
        }
    }

    /// <summary>
    /// Gets the kind of incoming message. Returns <see cref="IncomingMessageKind.Uninitialized"/> if the message has not been deserialized by the JSON parser.
    /// </summary>
    public IncomingMessageKind MessageKind
    {
        get
        {
            if (this.messagePacketType == IncomingMessageKind.Uninitialized)
            {
                if (this.document is not null)
                {
                    // If the document for this message packet has been successfully
                    // deserialized and a root element accessed, look for a "type"
                    // property in the root element, and, if its value is a string,
                    // capture that value as the message type. Otherwise, the packet
                    // type is "unknown".
                    if (this.payloadElement.ValueKind == JsonValueKind.Object && this.TryGetEnvelopeString("type", out string value))
                    {
                        this.messagePacketType = MapMessagePacketType(value);
                    }
                    else
                    {
                        this.messagePacketType = IncomingMessageKind.Unknown;
                    }
                }
            }

            return this.messagePacketType;
        }
    }

    /// <summary>
    /// Releases resources used by this <see cref="IncomingMessage"/>.
    /// </summary>
    public void Dispose()
    {
        if (this.isDisposed)
        {
            return;
        }

        this.document?.Dispose();
        this.document = null;
        this.memoryOwner.Dispose();
        this.isDisposed = true;
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Parses the incoming message data as a JSON document.
    /// </summary>
    /// <remarks>
    /// The transport can call this method more than once for a message. Once it has succeeded, further calls do
    /// nothing; after a failure, each call parses the data again. An override must allow for repeated calls.
    /// </remarks>
    public virtual void Parse()
    {
        if (this.document is null && this.messagePacketType != IncomingMessageKind.Filtered)
        {
            JsonDocument doc = JsonDocument.Parse(this.memoryOwner.Memory.Slice(0, this.MessageLength), DocumentOptions);
            if (this.documentTransformer is null)
            {
                this.document = doc;
            }
            else
            {
                JsonDocument? transformed;
                try
                {
                    transformed = this.documentTransformer(doc);
                }
                catch
                {
                    // Nothing references the parsed document once the exception propagates, so it
                    // is released here before the exception reaches the caller.
                    doc.Dispose();
                    throw;
                }

                if (transformed is null)
                {
                    // A discarded message keeps no document, so the parsed one is released now
                    // rather than being left for the garbage collector.
                    doc.Dispose();
                    this.messagePacketType = IncomingMessageKind.Filtered;
                    return;
                }

                // A transformer may hand back the very document it was given (a pass-through
                // transformer), in which case that document is kept as-is. If it returns a
                // different document, the original parsed document is no longer needed and
                // is disposed here; the transformed document is then owned by this message
                // and disposed with it.
                if (ReferenceEquals(transformed, doc))
                {
                    this.document = doc;
                }
                else
                {
                    doc.Dispose();
                    this.document = transformed;
                }
            }

            this.payloadElement = this.document.RootElement;
        }
    }

    /// <summary>
    /// Collects the extension properties found at the root of a payload object (the <c>result</c> of a
    /// command response or the <c>params</c> of an event): every property of that object that the
    /// payload type does not define.
    /// </summary>
    /// <param name="payloadPropertyName">The name of the envelope property holding the payload.</param>
    /// <param name="payloadTypeInfo">The type info of the type the payload was deserialized to.</param>
    /// <returns>The extension properties, keyed by name; <see langword="null"/> when there are none, or when
    /// the payload type captures its own extension data.</returns>
    /// <remarks>
    /// The payload type's <see cref="JsonTypeInfo.Properties"/> is metadata, so this works identically
    /// under reflection and under source generation, including for consumer-defined types. A property is
    /// considered defined by the type only if the serializer can assign it; a member marked
    /// <see cref="System.Text.Json.Serialization.JsonIgnoreAttribute"/> does not consume a wire property of the same name.
    /// </remarks>
    internal Dictionary<string, JsonElement>? CollectPayloadExtensionData(string payloadPropertyName, JsonTypeInfo payloadTypeInfo)
    {
        IList<JsonPropertyInfo> definedProperties = payloadTypeInfo.Properties;
        for (int i = 0; i < definedProperties.Count; i++)
        {
            if (definedProperties[i].IsExtensionData)
            {
                // The payload type declares its own [JsonExtensionData] member and has kept the leftovers itself.
                return null;
            }
        }

        // The payload has already been deserialized to the payload type, so it is present and an object.
        // Payload objects and their types both have at most a few dozen properties, so a linear scan per
        // wire property is cheaper than building and caching a lookup, and needs no shared state. The
        // dictionary is allocated only once a property turns out not to be consumed by the type: this runs
        // for every response and every event, and almost none of them carry extension properties.
        Dictionary<string, JsonElement>? extensionData = null;
        foreach (JsonProperty property in this.payloadElement.GetProperty(payloadPropertyName).EnumerateObject())
        {
            if (!IsConsumedBy(definedProperties, property.Name))
            {
                // Clone so the value outlives this message's pooled buffer.
                extensionData ??= [];
                extensionData[property.Name] = property.Value.Clone();
            }
        }

        return extensionData;
    }

    /// <summary>
    /// Attempts to get a command ID from the parsed incoming message payload.
    /// </summary>
    /// <param name="responseId">When this method returns, contains the command ID, if the incoming message payload has one.</param>
    /// <returns><see langword="true"/> if the incoming message has a command ID; otherwise, <see langword="false"/>.</returns>
    internal bool TryGetCommandId(out long responseId)
    {
        bool hasCommandId = false;
        long commandId = 0;
        if (this.TryGetEnvelopeProperty("id", out JsonElement idToken) && idToken.ValueKind == JsonValueKind.Number)
        {
            hasCommandId = idToken.TryGetInt64(out commandId);
        }

        responseId = commandId;
        return hasCommandId;
    }

    /// <summary>
    /// Attempts to get an event name from the parsed incoming message payload.
    /// </summary>
    /// <param name="eventName">When this method returns, contains the name of the event, if the incoming message payload has one.</param>
    /// <returns><see langword="true"/> if the incoming message has an event name; otherwise, <see langword="false"/>.</returns>
    internal bool TryGetEventName(out string eventName)
    {
        return this.TryGetEnvelopeString("method", out eventName);
    }

    /// <summary>
    /// Deserializes the payload of the incoming message as a command response.
    /// </summary>
    /// <param name="responseTypeInfo">The <see cref="JsonTypeInfo"/> for the type-specific command response data.</param>
    /// <returns>The deserialized <see cref="CommandResponseMessage"/>.</returns>
    internal CommandResponseMessage DeserializeCommandResponseMessage(JsonTypeInfo responseTypeInfo)
    {
        // Deserialize returns CommandResponseMessage or throws JsonException; null is unreachable
        // for a valid protocol response.
        return (CommandResponseMessage)this.payloadElement.Deserialize(responseTypeInfo)!;
    }

    /// <summary>
    /// Attempts to deserialize the payload of the incoming message as an error response.
    /// </summary>
    /// <param name="typeInfo">The <see cref="JsonTypeInfo"/> for the error response.</param>
    /// <param name="errorResponseMessage">When this method returns, contains the <see cref="ErrorResponseMessage"/> contained in the incoming message.</param>
    /// <returns><see langword="true"/> if the incoming message is a valid error response; otherwise, <see langword="false"/>.</returns>
    internal bool TryGetErrorResponse(JsonTypeInfo<ErrorResponseMessage> typeInfo, [NotNullWhen(true)] out ErrorResponseMessage? errorResponseMessage)
    {
        errorResponseMessage = this.payloadElement.Deserialize(typeInfo);
        return errorResponseMessage is not null;
    }

    /// <summary>
    /// Attempts to deserialize the payload of the incoming message as an event message.
    /// </summary>
    /// <param name="eventTypeInfo">The <see cref="JsonTypeInfo"/> for the type-specific event data.</param>
    /// <param name="eventMessage">When this method returns, contains the <see cref="EventMessage"/> contained in the incoming message.</param>
    /// <returns><see langword="true"/> if the incoming message contains valid event data; otherwise, <see langword="false"/>.</returns>
    internal bool TryDeserializeEventMessage(JsonTypeInfo eventTypeInfo, [NotNullWhen(true)] out EventMessage? eventMessage)
    {
        if (this.payloadElement.Deserialize(eventTypeInfo) is EventMessage message)
        {
            eventMessage = message;
            return true;
        }

        eventMessage = null;
        return false;
    }

    /// <summary>
    /// Determines whether a wire property is consumed by one of a payload type's members. Only members the
    /// serializer can assign consume a wire property: members marked
    /// <see cref="System.Text.Json.Serialization.JsonIgnoreAttribute"/>, and getter-only members, have no
    /// setter, so a wire property carrying their name is not consumed by the type and is extension data.
    /// </summary>
    /// <param name="definedProperties">The properties the payload type defines.</param>
    /// <param name="wirePropertyName">The name of the wire property.</param>
    /// <returns><see langword="true"/> if a member consumes the property; otherwise <see langword="false"/>.</returns>
    private static bool IsConsumedBy(IList<JsonPropertyInfo> definedProperties, string wirePropertyName)
    {
        for (int i = 0; i < definedProperties.Count; i++)
        {
            JsonPropertyInfo definedProperty = definedProperties[i];
            if (definedProperty.Set is not null && string.Equals(definedProperty.Name, wirePropertyName, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static IncomingMessageKind MapMessagePacketType(string messageTypeString)
    {
        return messageTypeString switch
        {
            "success" => IncomingMessageKind.CommandResponse,
            "error" => IncomingMessageKind.ErrorResponse,
            "event" => IncomingMessageKind.Event,
            _ => IncomingMessageKind.Unknown,
        };
    }

    // Parsing accepts text that is not valid Unicode, such as an escaped lone surrogate, and reading it as a
    // string throws. A property that cannot be read is treated as missing, so the message is reported as unknown.
    private bool TryGetEnvelopeProperty(string propertyName, out JsonElement value)
    {
        try
        {
            return this.payloadElement.TryGetProperty(propertyName, out value);
        }
        catch (InvalidOperationException)
        {
            value = default;
            return false;
        }
    }

    private bool TryGetEnvelopeString(string propertyName, out string value)
    {
        value = string.Empty;
        if (!this.TryGetEnvelopeProperty(propertyName, out JsonElement element) || element.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        try
        {
            // The element is a JSON string, for which GetString never returns null.
            value = element.GetString()!;
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }
}
