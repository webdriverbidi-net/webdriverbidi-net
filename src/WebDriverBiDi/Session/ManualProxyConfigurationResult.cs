// <copyright file="ManualProxyConfigurationResult.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Session;

using System.Text.Json.Serialization;
using WebDriverBiDi.JsonConverters;

/// <summary>
/// Object representing a read-only manual proxy configuration used by the browser for this session.
/// </summary>
public record ManualProxyConfigurationResult : ProxyConfigurationResult
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ManualProxyConfigurationResult"/> class.
    /// </summary>
    [JsonConstructor]
    internal ManualProxyConfigurationResult()
        : base()
    {
        this.ProxyType = ProxyType.Manual;
    }

    /// <summary>
    /// Gets the address to be used to proxy HTTP commands.
    /// </summary>
    [JsonPropertyName("httpProxy")]
    [JsonInclude]
    public string? HttpProxy { get; internal set; }

    /// <summary>
    /// Gets the address to be used to proxy HTTPS commands.
    /// </summary>
    [JsonPropertyName("sslProxy")]
    [JsonInclude]
    public string? SslProxy { get; internal set; }

    /// <summary>
    /// Gets the address of a SOCKS proxy used to proxy commands.
    /// </summary>
    [JsonPropertyName("socksProxy")]
    [JsonInclude]
    public string? SocksProxy { get; internal set; }

    /// <summary>
    /// Gets the version of the SOCKS proxy to be used.
    /// </summary>
    [JsonPropertyName("socksVersion")]
    [JsonInclude]
    public ulong? SocksVersion { get; internal set; }

    /// <summary>
    /// Gets the read-only list of addresses to be bypassed by the proxy, if any.
    /// </summary>
    /// <remarks>
    /// This is <see langword="null"/> when the browser does not report the list. That has the same meaning as an
    /// empty list: no addresses bypass the proxy.
    /// </remarks>
    [JsonIgnore]
    public IList<string>? NoProxyAddresses => this.SerializableNoProxyAddresses?.AsReadOnly();

    /// <summary>
    /// Gets or sets the list of addresses to be bypassed by the proxy for serialization purposes.
    /// </summary>
    [JsonPropertyName("noProxy")]
    [JsonInclude]
    [JsonConverter(typeof(NonNullElementListJsonConverter<string>))]
    internal List<string>? SerializableNoProxyAddresses { get; set; }
}
