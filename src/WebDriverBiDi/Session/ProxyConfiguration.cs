// <copyright file="ProxyConfiguration.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Session;

using System.Text.Json.Serialization;

/// <summary>
/// The base class for a proxy to be used by the browser. Create one of the derived types,
/// <see cref="DirectProxyConfiguration"/>, <see cref="AutoDetectProxyConfiguration"/>,
/// <see cref="ManualProxyConfiguration"/>, <see cref="PacProxyConfiguration"/> or
/// <see cref="SystemProxyConfiguration"/>.
/// </summary>
[JsonDerivedType(typeof(DirectProxyConfiguration))]
[JsonDerivedType(typeof(AutoDetectProxyConfiguration))]
[JsonDerivedType(typeof(ManualProxyConfiguration))]
[JsonDerivedType(typeof(PacProxyConfiguration))]
[JsonDerivedType(typeof(SystemProxyConfiguration))]
public abstract class ProxyConfiguration
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ProxyConfiguration"/> class.
    /// </summary>
    protected ProxyConfiguration()
    {
    }

    /// <summary>
    /// Gets the type of proxy configuration.
    /// </summary>
    [JsonPropertyName("proxyType")]
    public abstract string ProxyType { get; }

    /// <summary>
    /// Gets the dictionary of additional properties to send with this proxy configuration.
    /// </summary>
    /// <remarks>
    /// An entry may not reuse the name of a property this type already serializes; doing so would write that name
    /// twice in the same JSON object, and a JSON object with a duplicate name has no defined meaning. Sending a
    /// command that contains such an entry throws <see cref="WebDriverBiDiSerializationException"/> rather than
    /// emitting the ambiguous payload. Set the typed property instead.
    /// </remarks>
    [JsonExtensionData]
    public Dictionary<string, object?> AdditionalData { get; } = [];
}
