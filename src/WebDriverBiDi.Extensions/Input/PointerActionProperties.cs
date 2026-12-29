// <copyright file="PointerActionProperties.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Input;

/// <summary>
/// Represents the optional properties of a pointer action.
/// </summary>
/// <remarks>
/// A property that is not set is not sent. The WebDriver specifications define no value for it then; the defaults given
/// here are those of Pointer Events Level 3 for hardware that does not report the property.
/// </remarks>
public class PointerActionProperties
{
    /// <summary>
    /// Gets or sets the width of the pointer in pixels. If omitted, defaults to 1.
    /// </summary>
    public ulong? Width { get; set; }

    /// <summary>
    /// Gets or sets the height of the pointer in pixels. If omitted, defaults to 1.
    /// </summary>
    public ulong? Height { get; set; }

    /// <summary>
    /// Gets or sets the pressure of the pointer on the surface, between 0.0 and 1.0. If omitted, defaults to 0.5 while a
    /// button is pressed, and otherwise to 0.0.
    /// </summary>
    public double? Pressure { get; set; }

    /// <summary>
    /// Gets or sets the tangential pressure of the pointer on the surface. If omitted, defaults to 0.0.
    /// </summary>
    public double? TangentialPressure { get; set; }

    /// <summary>
    /// Gets or sets the twist of the pointer in degrees, between 0 and 359, on the surface. If omitted, defaults to 0.
    /// </summary>
    public ulong? Twist { get; set; }

    /// <summary>
    /// Gets or sets the altitude angle (angle from the horizontal) of the pointer device, in radians, between 0 and pi / 2.
    /// If omitted, defaults to pi / 2, a pointer perpendicular to the surface.
    /// </summary>
    public double? AltitudeAngle { get; set; }

    /// <summary>
    /// Gets or sets the azimuth angle of the pointer device, in radians, between 0 and 2 * pi, increasing clockwise from
    /// the direction of increasing X (the "3 o'clock" direction from the point of contact). If omitted, defaults to 0.0.
    /// </summary>
    public double? AzimuthAngle { get; set; }
}
