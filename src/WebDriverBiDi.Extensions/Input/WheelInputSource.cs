// <copyright file="WheelInputSource.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Input;

/// <summary>
/// A wheel input source, like a mouse wheel, primarily for providing discrete consecutive input values.
/// </summary>
public class WheelInputSource : InputSource
{
    /// <summary>
    /// Initializes a new instance of the <see cref="WheelInputSource"/> class.
    /// </summary>
    /// <param name="sourceId">The unique ID of the input source.</param>
    internal WheelInputSource(string sourceId)
        : base(sourceId)
    {
    }

    /// <summary>
    /// Gets the kind of source for this input device.
    /// </summary>
    public override InputSourceKind DeviceKind => InputSourceKind.Wheel;

    /// <summary>
    /// Creates a wheel scroll action, simulating the scroll of the wheel.
    /// </summary>
    /// <param name="x">The horizontal position of the pointer during the scroll, measured in CSS pixels from the origin.</param>
    /// <param name="y">The vertical position of the pointer during the scroll, measured in CSS pixels from the origin.</param>
    /// <param name="deltaX">The total horizontal distance to scroll, measured in CSS pixels.</param>
    /// <param name="deltaY">The total vertical distance to scroll, measured in CSS pixels.</param>
    /// <param name="origin">Optional origin point for the wheel scroll. Defaults to <see langword="null"/>, which implies the origin is the browser view port. The remote end rejects <see cref="Origin.Pointer"/> for a scroll.</param>
    /// <param name="duration">Optional duration for the wheel scroll. Defaults to <see langword="null"/>, which implies a zero duration.</param>
    /// <returns>The <see cref="InputAction"/> representing the action.</returns>
    public InputAction CreateScroll(long x, long y, long deltaX, long deltaY, Origin? origin = null, TimeSpan? duration = null)
    {
        WheelScrollAction action = new(x, y, deltaX, deltaY)
        {
            Duration = duration,
            Origin = origin,
        };
        return new InputAction(this.SourceId, action);
    }
}
