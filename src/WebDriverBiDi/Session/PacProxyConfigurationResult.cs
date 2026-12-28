// <copyright file="PacProxyConfigurationResult.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Session;

using System.Text.Json.Serialization;

/// <summary>
/// Object representing a read only proxy autoconfig used by the browser for this session.
/// </summary>
public record PacProxyConfigurationResult : ProxyConfigurationResult
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PacProxyConfigurationResult"/> class.
    /// </summary>
    [JsonConstructor]
    internal PacProxyConfigurationResult()
        : base()
    {
        this.ProxyType = ProxyType.ProxyAutoConfig;
    }

    /// <summary>
    /// Gets the URL to the proxy autoconfig (PAC) settings.
    /// </summary>
    [JsonPropertyName("proxyAutoconfigUrl")]
    [JsonRequired]
    [JsonInclude]
    public string ProxyAutoConfigUrl { get; internal set; } = string.Empty;
}
