// <copyright file="ProxyConfigurationResult.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Session;

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;
using WebDriverBiDi.Internal;
using WebDriverBiDi.JsonConverters;

/// <summary>
/// Object representing a read-only proxy settings object that is being used by the browser in this session.
/// </summary>
[JsonConverter(typeof(DiscriminatedUnionJsonConverter<ProxyConfigurationResult>))]
[DiscriminatedTypeProperty("proxyType")]
[DiscriminatedDerivedType(typeof(DirectProxyConfigurationResult), "direct")]
[DiscriminatedDerivedType(typeof(AutoDetectProxyConfigurationResult), "autodetect")]
[DiscriminatedDerivedType(typeof(ManualProxyConfigurationResult), "manual")]
[DiscriminatedDerivedType(typeof(PacProxyConfigurationResult), "pac")]
[DiscriminatedDerivedType(typeof(SystemProxyConfigurationResult), "system")]
public abstract record ProxyConfigurationResult
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ProxyConfigurationResult"/> class.
    /// </summary>
    internal ProxyConfigurationResult()
    {
        this.AdditionalData = ReceivedDataDictionary.EmptyDictionary;
    }

    /// <summary>
    /// Gets the type of proxy configuration.
    /// </summary>
    [JsonPropertyName("proxyType")]
    [JsonRequired]
    [JsonInclude]
    public ProxyType ProxyType { get; internal set; }

    /// <summary>
    /// Gets a read-only dictionary of additional properties deserialized with this proxy result.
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
    /// Gets or sets additional properties deserialized with this proxy result.
    /// </summary>
    [JsonExtensionData]
    [JsonInclude]
    internal Dictionary<string, JsonElement> SerializableAdditionalData { get; set; } = [];

    /// <summary>
    /// Casts this <see cref="ProxyConfigurationResult"/> to a type-specific proxy configuration result,
    /// throwing if it is not of that type. Use <see cref="TryAs{T}"/> to test without throwing.
    /// </summary>
    /// <typeparam name="T">A <see cref="ProxyConfigurationResult"/> type to cast to.</typeparam>
    /// <returns>This instance cast to the specified correct type.</returns>
    /// <exception cref="WebDriverBiDiException">Thrown if this ProxyConfigurationResult is not the specified type.</exception>
    public T As<T>()
        where T : ProxyConfigurationResult
    {
        if (this is T castValue)
        {
            return castValue;
        }

        throw new WebDriverBiDiException($"ProxyConfigurationResult of type '{this.ProxyType}' cannot be cast to type '{typeof(T).Name}'");
    }

    /// <summary>
    /// Attempts to cast this <see cref="ProxyConfigurationResult"/> to a type-specific proxy
    /// configuration result, returning <see langword="false"/> rather than throwing when it
    /// is not of that type.
    /// </summary>
    /// <typeparam name="T">The specific type of ProxyConfigurationResult to return.</typeparam>
    /// <param name="result">When this method returns, contains the cast value or null if the cast failed.</param>
    /// <returns><see langword="true"/> if the cast was successful; otherwise, <see langword="false"/>.</returns>
    public bool TryAs<T>([NotNullWhen(true)] out T? result)
        where T : ProxyConfigurationResult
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
