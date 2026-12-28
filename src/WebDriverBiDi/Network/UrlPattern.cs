// <copyright file="UrlPattern.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Network;

using System.Text.Json.Serialization;

/// <summary>
/// The base class for a URL pattern used to match network traffic. Create one of the derived types,
/// <see cref="UrlPatternPattern"/> or <see cref="UrlPatternString"/>.
/// </summary>
[JsonDerivedType(typeof(UrlPatternPattern))]
[JsonDerivedType(typeof(UrlPatternString))]
public abstract class UrlPattern
{
    /// <summary>
    /// Initializes a new instance of the <see cref="UrlPattern"/> class.
    /// </summary>
    protected UrlPattern()
    {
    }

    /// <summary>
    /// Gets the type of this UrlPattern.
    /// </summary>
    [JsonPropertyName("type")]
    public abstract string Type { get; }
}
