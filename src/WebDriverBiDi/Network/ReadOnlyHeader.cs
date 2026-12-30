// <copyright file="ReadOnlyHeader.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Network;

using System.Text.Json.Serialization;

/// <summary>
/// A read-only header of a request or a response.
/// </summary>
public record ReadOnlyHeader
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ReadOnlyHeader"/> class.
    /// </summary>
    [JsonConstructor]
    internal ReadOnlyHeader()
    {
    }

    /// <summary>
    /// Gets the name of the header.
    /// </summary>
    [JsonPropertyName("name")]
    [JsonRequired]
    [JsonInclude]
    public string Name { get; internal set; } = string.Empty;

    /// <summary>
    /// Gets the value of the header.
    /// </summary>
    [JsonPropertyName("value")]
    [JsonRequired]
    [JsonInclude]
    public BytesValue Value { get; internal set; } = BytesValue.Empty;
}
