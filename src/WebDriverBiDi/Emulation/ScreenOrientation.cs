// <copyright file="ScreenOrientation.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Emulation;

using System.Text.Json.Serialization;

/// <summary>
/// Represents the screen orientation settings for emulation.
/// </summary>
public class ScreenOrientation
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ScreenOrientation"/> class.
    /// </summary>
    /// <param name="naturalScreenOrientation">The natural screen orientation of the emulated display.</param>
    /// <param name="screenOrientationType">The current orientation of the emulated display.</param>
    public ScreenOrientation(ScreenOrientationNatural naturalScreenOrientation, ScreenOrientationType screenOrientationType)
    {
        this.NaturalScreenOrientation = naturalScreenOrientation;
        this.ScreenOrientationType = screenOrientationType;
    }

    /// <summary>
    /// Gets or sets the natural screen orientation of the emulated display.
    /// </summary>
    [JsonPropertyName("natural")]
    public ScreenOrientationNatural NaturalScreenOrientation { get; set; }

    /// <summary>
    /// Gets or sets the current orientation of the emulated display.
    /// </summary>
    [JsonPropertyName("type")]
    public ScreenOrientationType ScreenOrientationType { get; set; }
}
