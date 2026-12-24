// <copyright file="RemoteValue.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Script;

using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;
using WebDriverBiDi.JsonConverters;

/// <summary>
/// Object representing a remote value in the browser.
/// </summary>
[JsonConverter(typeof(DiscriminatedUnionJsonConverter<RemoteValue>))]
[DiscriminatedTypeProperty("type", UnmatchedValueType = typeof(ObjectReferenceRemoteValue))]
[DiscriminatedDerivedType(typeof(NullRemoteValue), "null")]
[DiscriminatedDerivedType(typeof(UndefinedRemoteValue), "undefined")]
[DiscriminatedDerivedType(typeof(StringRemoteValue), "string")]
[DiscriminatedDerivedType(typeof(NumberRemoteValue), "number")]
[DiscriminatedDerivedType(typeof(BooleanRemoteValue), "boolean")]
[DiscriminatedDerivedType(typeof(BigIntegerRemoteValue), "bigint")]
[DiscriminatedDerivedType(typeof(DateRemoteValue), "date")]
[DiscriminatedDerivedType(typeof(RegExpRemoteValue), "regexp")]
[DiscriminatedDerivedType(typeof(NodeRemoteValue), "node")]
[DiscriminatedDerivedType(typeof(WindowProxyRemoteValue), "window")]
[DiscriminatedDerivedType(typeof(CollectionRemoteValue), "array")]
[DiscriminatedDerivedType(typeof(CollectionRemoteValue), "set")]
[DiscriminatedDerivedType(typeof(CollectionRemoteValue), "nodelist")]
[DiscriminatedDerivedType(typeof(CollectionRemoteValue), "htmlcollection")]
[DiscriminatedDerivedType(typeof(KeyValuePairCollectionRemoteValue), "object")]
[DiscriminatedDerivedType(typeof(KeyValuePairCollectionRemoteValue), "map")]
public abstract record RemoteValue
{
    /// <summary>
    /// Initializes a new instance of the <see cref="RemoteValue"/> class.
    /// </summary>
    [JsonConstructor]
    internal RemoteValue()
    {
    }

    /// <summary>
    /// Gets the type of this RemoteValue.
    /// </summary>
    [JsonPropertyName("type")]
    [JsonInclude]
    public virtual RemoteValueType Type { get; internal set; }

    /// <summary>
    /// Converts this <see cref="RemoteValue"/> to a <see cref="LocalValue"/> for use with sending to the protocol remote end.
    /// </summary>
    /// <returns>A <see cref="LocalValue"/> representing the this <see cref="RemoteValue"/> value.</returns>
    /// <exception cref="WebDriverBiDiException">
    /// Thrown when the value cannot be referred to: an object without a handle, a node with neither a shared ID nor a
    /// handle, or a collection whose contents were not serialized or contain such a value.
    /// </exception>
    public abstract LocalValue ToLocalValue();

    /// <summary>
    /// Casts this <see cref="RemoteValue"/> to the specified type-specific RemoteValue type, throwing if
    /// it is not of that type. Use <see cref="TryAs{T}"/> to test without throwing.
    /// </summary>
    /// <typeparam name="T">The type-specific RemoteValue type to cast to.</typeparam>
    /// <returns>This RemoteValue, cast to the specified type-specific RemoteValue type.</returns>
    /// <exception cref="WebDriverBiDiException">Thrown if this RemoteValue cannot be cast to the specified type.</exception>
    public T As<T>()
        where T : RemoteValue
    {
        if (this is T converted)
        {
            return converted;
        }

        throw new WebDriverBiDiException($"RemoteValue of type '{this.Type}' cannot be cast to type '{typeof(T).Name}'");
    }

    /// <summary>
    /// Attempts to cast this <see cref="RemoteValue"/> to the specified type-specific RemoteValue type,
    /// returning <see langword="false"/> rather than throwing when it is not of that type.
    /// </summary>
    /// <typeparam name="T">The type-specific RemoteValue type to cast to.</typeparam>
    /// <param name="result">When this method returns, contains the cast value or null if the cast failed.</param>
    /// <returns><see langword="true"/> if the cast was successful; otherwise, <see langword="false"/>.</returns>
    public bool TryAs<T>([NotNullWhen(true)] out T? result)
        where T : RemoteValue
    {
        if (this is T converted)
        {
            result = converted;
            return true;
        }

        result = null;
        return false;
    }
}
