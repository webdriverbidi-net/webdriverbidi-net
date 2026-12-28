// <copyright file="SetClientWindowStateRectCommandParameters.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Browser;

using System.Text.Json.Serialization;

/// <summary>
/// Provides parameters for the browser.setClientWindowState command that put the client window in the normal state,
/// optionally with a given size and position.
/// </summary>
public class SetClientWindowStateRectCommandParameters : SetClientWindowStateCommandParameters
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SetClientWindowStateRectCommandParameters"/> class.
    /// </summary>
    /// <param name="clientWindowId">The ID of the client window for which to set the state.</param>
    public SetClientWindowStateRectCommandParameters(string clientWindowId)
        : base(clientWindowId)
    {
    }

    /// <summary>
    /// Gets the state in which to put the client window, which is always "normal".
    /// </summary>
    [JsonPropertyName("state")]
    public string State => "normal";

    /// <summary>
    /// Gets or sets the width, in CSS pixels, of the client window.
    /// </summary>
    [JsonPropertyName("width")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ulong? Width { get; set; }

    /// <summary>
    /// Gets or sets the height, in CSS pixels, of the client window.
    /// </summary>
    [JsonPropertyName("height")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ulong? Height { get; set; }

    /// <summary>
    /// Gets or sets the position, in CSS pixels, of the left edge of the client window.
    /// </summary>
    [JsonPropertyName("x")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? X { get; set; }

    /// <summary>
    /// Gets or sets the position, in CSS pixels, of the top edge of the client window.
    /// </summary>
    [JsonPropertyName("y")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? Y { get; set; }
}
